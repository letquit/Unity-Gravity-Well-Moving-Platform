using System;
using UnityEngine;
using Utilities; // 提供 With() 扩展方法用于不可变修改 Vector3/Quaternion

/// <summary>
/// 重力井控制器（径向对齐模式）
/// 
/// 工作原理：
/// 1. TriggerArea 维护区域内刚体列表
/// 2. FixedUpdate 中遍历列表，计算每个刚体到井轴线的垂线方向
/// 3. 通过 MoveRotation 将刚体的 up 轴对齐到该垂线方向
/// 4. 离开区域时重置为水平朝向
/// 
/// ⚠️ 关键约束：
/// - 必须配合 TriggerArea 组件使用（RequireComponent 保证）
/// - 仅控制旋转，不施加线性力（需额外组件处理吸引/排斥）
/// - 使用 MoveRotation 而非直接修改 rotation，确保物理模拟正确插值
/// </summary>
[RequireComponent(typeof(TriggerArea))]
public class GravityWell : MonoBehaviour
{
    private TriggerArea triggerArea;

    private void Start()
    {
        // RequireComponent 保证此处不会返回 null
        triggerArea = GetComponent<TriggerArea>();
    }

    /// <summary>
    /// 物理帧更新：对区域内所有刚体执行重力对齐
    /// 
    /// ⚠️ 为什么用 FixedUpdate 而非 Update？
    /// MoveRotation 是物理指令，必须在物理步长内调用才能被 PhysX 正确处理。
    /// 在 Update 中调用会导致抖动和预测失败。
    /// </summary>
    private void FixedUpdate()
    {
        // 使用索引 for 循环而非 foreach，避免 List 的 Enumerator GC 分配
        // ⚠️ 注意：若 TriggerArea 内部列表在遍历中被修改（多Collider进出），
        // 可能抛出 IndexOutOfRangeException。生产环境应使用快照或倒序遍历。
        for (int i = 0; i < triggerArea.RigidBodies.Count; i++)
        {
            Rigidbody rb = triggerArea.RigidBodies[i];
            
            // === 核心数学：点到轴线的垂线方向 ===
            // 1. 从井中心指向刚体的向量
            Vector3 directionToRb = rb.transform.position - transform.position;
            
            // 2. 将该向量投影到井的前向轴上
            // projection = dot(directionToRb, forward) * forward
            // 结果是从井中心沿轴线到"刚体在轴线上最近点"的向量
            Vector3 projection = Vector3.Project(directionToRb, transform.forward);

            // 3. 轴线上离刚体最近的点（即"局部重力中心"）
            Vector3 center = projection + transform.position;
            
            // 4. 从刚体指向该最近点的方向 = 局部"下"方向的反方向 = 目标"上"方向
            Vector3 directionToCenter = center - rb.transform.position;
            
            // 5. 执行对齐
            RotateRigidbody(rb, directionToCenter);
        }
    }

    /// <summary>
    /// 刚体离开重力井时重置朝向
    /// 
    /// ⚠️ 架构问题：此回调与 TriggerArea 存在职责重叠
    /// TriggerArea 已在 OnTriggerExit 中移除刚体，但本组件也监听同一事件。
    /// Unity 允许同一 GameObject 上多个脚本各自接收物理回调，
    /// 但执行顺序不确定，可能导致状态不一致。
    /// 
    /// 推荐改进：由 TriggerArea 暴露 OnBodyExited 事件，
    /// GravityWell 订阅该事件而非直接监听 OnTriggerExit。
    /// </summary>
    private void OnTriggerExit(Collider col)
    {
        if (col.TryGetComponent(out Rigidbody rb))
        {
            // 传入零向量作为特殊标记，表示"无重力对齐目标"
            RotateRigidbody(rb, Vector3.zero);
            
            // 重置为纯 Yaw 旋转（消除 Pitch/Roll 残留）
            // With(x:0, z:0) 是不可变修改，返回新 Vector3，不修改原值
            Vector3 eulerAngles = rb.rotation.eulerAngles.With(x: 0f, z: 0f);
            rb.MoveRotation(Quaternion.Euler(eulerAngles));
        }
    }

    /// <summary>
    /// 安全旋转刚体
    /// 
    /// 当 targetDirection 为零向量时（退出时的特殊标记），
    /// Normalize 会产生 NaN → FromToRotation 返回 identity → 
    /// finalRotation = identity * currentRotation = currentRotation
    /// 即零向量输入等价于"不做任何旋转"，这是安全的退化行为。
    /// 
    /// ⚠️ 但依赖 NaN 的安全行为是脆弱的隐式契约，
    /// 建议在方法开头显式检查 zero vector 并 early return。
    /// </summary>
    private void RotateRigidbody(Rigidbody rb, Vector3 targetDirection)
    {
        // ⚠️ Normalize 原地修改参数，若传入零向量则结果为 NaN
        // 建议改为：if (targetDirection.sqrMagnitude < 1e-8f) return;
        targetDirection.Normalize();

        // 计算从当前 up 到目标方向的增量旋转
        Quaternion rotationDifference = Quaternion.FromToRotation(rb.transform.up, targetDirection);
        
        // 应用增量到当前旋转
        // 顺序重要：delta * current（局部空间叠加），而非 current * delta（世界空间叠加）
        Quaternion finalRotation = rotationDifference * rb.transform.rotation;
        
        // MoveRotation 在下一个物理步长中平滑过渡到目标旋转
        // 比直接赋值 rb.rotation 更安全，支持连续碰撞检测(CCD)
        rb.MoveRotation(finalRotation);
    }
}