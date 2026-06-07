using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 协程等待对象缓存池（零分配优化）
/// 
/// 设计动机：
/// Unity 原生的 WaitForFixedUpdate / WaitForEndOfFrame 每次 new 都会产生 GC 分配。
/// 在高频协程（如每帧 yield return）中，累积的 GC 会导致周期性卡顿。
/// 
/// 解决方案：
/// 这些等待对象是无状态的单例语义对象，创建一次即可无限复用。
/// 通过静态只读属性暴露，所有消费者共享同一实例，彻底消除分配。
/// 
/// ⚠️ 注意：仅适用于无参数的等待对象。
/// WaitForSeconds 因参数不同无法全局缓存（但可用字典/对象池局部缓存）。
/// </summary>
public static class WaitFor
{
    private static readonly WaitForFixedUpdate fixedUpdate = new WaitForFixedUpdate();
    public static WaitForFixedUpdate FixedUpdate => fixedUpdate;
    
    private static readonly WaitForEndOfFrame endOfFrame = new WaitForEndOfFrame();
    public static WaitForEndOfFrame EndOfFrame => endOfFrame;
}

/// <summary>
/// 运动学移动平台控制器
/// 
/// 架构概览：
///   Waypoints[] → MovePlatform() → rb.transform.position += delta
///                                      ↓
///                              TriggerArea.RigidBodies
///                                      ↓
///                              passenger.MovePosition(+delta)
/// 
/// 核心设计决策：
/// 1. Kinematic Rigidbody：不受外力影响，但参与物理查询和触发器检测
/// 2. 位移同步而非力传递：避免摩擦力不足导致的滑动/掉落
/// 3. LateFixedUpdate 模式：确保平台位移在所有物理计算之后执行，
///    使乘客在同一物理帧内被同步移动，减少视觉延迟
/// </summary>
[RequireComponent(typeof(TriggerArea))]
public class MovingPlatform : MonoBehaviour
{
    [SerializeField] private float movementSpeed = 5f;
    [SerializeField] private float waitTime = 2f;
    [SerializeField] private bool reverseDirection;
    [SerializeField] private List<Transform> waypoints = new();

    private bool isWaiting;
    private int currentWaypointIndex;
    private Transform currentWaypoint;

    private TriggerArea triggerArea;
    private Rigidbody rb;

    private void Start()
    {
        rb = GetComponent<Rigidbody>();
        triggerArea = GetComponent<TriggerArea>();

        // === Kinematic 平台的标准配置 ===
        rb.freezeRotation = true;   // 防止碰撞导致平台旋转
        rb.useGravity = false;      // 平台不受重力影响
        rb.isKinematic = true;      // 关键：由脚本控制位置，不参与动力学模拟
                                    // 但仍可触发 OnTriggerEnter/Exit 和 Raycast

        if (waypoints.Count <= 0)
        {
            Debug.LogWarning($"No waypoints have been assigned to {name}!");
        }
        else
        {
            currentWaypoint = waypoints[currentWaypointIndex];
        }
        
        // 启动两个独立协程：计时器和物理更新循环
        StartCoroutine(WaitRoutine());
        StartCoroutine(LateFixedUpdate());
    }

    /// <summary>
    /// 等待计时协程
    /// 
    /// 设计亮点：使用 Helpers.GetWaitForSeconds(waitTime) 而非 new WaitForSeconds()
    /// 这暗示项目中存在 WaitForSeconds 的对象池/缓存机制，
    /// 与 WaitFor 类的理念一致，进一步减少 GC 压力。
    /// 
    /// ⚠️ 潜在问题：协程永不停止。即使平台被销毁，协程可能残留。
    /// 应在 OnDestroy 中 StopAllCoroutines() 或使用 CancellationToken。
    /// </summary>
    private IEnumerator WaitRoutine()
    {
        WaitForSeconds duration = Helpers.GetWaitForSeconds(waitTime);
        while (true)
        {
            if (isWaiting)
            {
                yield return duration;
                isWaiting = false;
            }
            
            // 非等待状态时每帧检查一次，开销极低
            yield return null;
        }
    }
    
    /// <summary>
    /// 物理更新协程（替代 FixedUpdate）
    /// 
    /// 为什么用协程而非 FixedUpdate？
    /// 1. 执行顺序可控：yield return WaitFor.FixedUpdate 保证在当前帧
    ///    所有原生 FixedUpdate 之后执行，避免与玩家物理逻辑竞争
    /// 2. 生命周期管理：协程随组件禁用自动暂停，比 FixedUpdate 更灵活
    /// 3. 零分配：复用 WaitFor.FixedUpdate 单例，无 GC
    /// </summary>
    private IEnumerator LateFixedUpdate()
    {
        while (true)
        {
            yield return WaitFor.FixedUpdate;
            MovePlatform();
        }
    }
    
    /// <summary>
    /// 切换到下一个路径点
    /// 
    /// 环形索引算法：(index + count) % count
    /// - 正向：(i+1+n)%n → 到达末尾时回到0
    /// - 反向：(i-1+n)%n → C# 取模对负数返回负值，+n 修正为正索引
    /// 
    /// ⚠️ 当前仅支持单向循环。若需往返（pingpong），
    /// 应添加 direction 变量并在端点处翻转，而非全局 reverseDirection。
    /// </summary>
    private void UpdateWaypoint()
    {
        currentWaypointIndex += reverseDirection ? -1 : 1;
        
        // 安全的环形取模，兼容正负方向
        currentWaypointIndex = (currentWaypointIndex + waypoints.Count) % waypoints.Count;
        
        currentWaypoint = waypoints[currentWaypointIndex];
        isWaiting = true;
    }
    
    /// <summary>
    /// 核心移动逻辑：平台位移 + 乘客同步
    /// 
    /// 位移同步原理：
    /// 平台本帧移动了 delta，则区域内所有刚体也移动相同的 delta。
    /// 这等价于在一个完美的惯性参考系中，乘客相对于平台静止。
    /// 相比依赖摩擦力，这种方式：
    /// ✅ 不会滑动/掉落
    /// ✅ 不受质量比影响
    /// ✅ 精确可预测
    /// ❌ 丢失了真实的惯性手感（可通过额外叠加惯性力补偿）
    /// </summary>
    private void MovePlatform()
    {
        if (waypoints.Count <= 0 || isWaiting) return;

        Vector3 toNextWaypoint = currentWaypoint.position - transform.position;
        
        // ⚠️ Time.deltaTime 在 FixedUpdate/WaitFor.FixedUpdate 中等于 fixedDeltaTime
        // Unity 自动替换，无需手动使用 Time.fixedDeltaTime
        Vector3 movement = toNextWaypoint.normalized * (movementSpeed * Time.deltaTime);

        // 到达判定：本帧位移 ≥ 剩余距离，或速度为零（防除零保护）
        if (movement.magnitude >= toNextWaypoint.magnitude || movement.magnitude == 0f)
        {
            // 精确吸附到路径点，消除浮点累积误差
            rb.transform.position = currentWaypoint.position;
            UpdateWaypoint();
        }
        else
        {
            rb.transform.position += movement;
        }

        // === 乘客同步 ===
        // 将平台的位移增量原样施加给区域内所有刚体
        // MovePosition 是物理安全的位移方式，支持插值和 CCD
        for (var i = 0; i < triggerArea.RigidBodies.Count; i++)
        {
            Rigidbody rigidBody = triggerArea.RigidBodies[i];
            rigidBody.MovePosition(rigidBody.position + movement);
        }
    }
}