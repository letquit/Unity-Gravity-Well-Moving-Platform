using UnityEngine;

/// <summary>
/// 直角翻转触发器
/// 
/// 核心功能：当刚体进入触发区域时，将其朝向的"上"轴对齐到触发器的 forward 方向，
/// 并根据角色当前朝向智能选择新的前向轴，最小化视觉旋转突变。
/// 
/// ⚠️ 设计约定：
/// - 触发器的 transform.forward 代表目标表面的"新上方向"
/// - 仅对附带 Rigidbody 的对象生效（过滤非物理对象）
/// - 瞬时翻转，无插值过渡（适用于快节奏平台跳跃）
/// </summary>
public class RightAngleFlip : MonoBehaviour
{
    /// <summary>
    /// 触发器入口回调
    /// 
    /// ⚠️ 前提条件：
    /// 1. 本 GameObject 的 Collider 必须勾选 Is Trigger
    /// 2. 进入对象必须挂载 Rigidbody（否则 OnTriggerEnter 不会触发）
    /// 3. 两者 Layer 必须在 Physics Matrix 中配置为可触发交互
    /// </summary>
    private void OnTriggerEnter(Collider col)
    {
        // 安全检查：仅响应带刚体的对象
        // col.attachedRigidbody 比 col.GetComponent<Rigidbody>() 更高效，
        // 它直接返回 Collider 所属的刚体引用，无需组件搜索
        if (col.attachedRigidbody != null)
        {
            // 使用触发器自身的 forward 作为目标"上"方向
            // 这意味着在编辑器中旋转触发器即可定义任意朝向的重力面
            FlipDirection(transform.forward, col.attachedRigidbody.transform);
        }
    }

    /// <summary>
    /// 执行朝向翻转
    /// 
    /// 算法核心思想：
    /// 1. 新 Up = wallNormal（强制对齐）
    /// 2. 新 Forward = 旧朝向在墙面上的投影中，与原始方向最接近的那个轴
    /// 
    /// 为什么需要投影比较？
    /// 当角色从地面走上墙壁时，旧的 forward 和 right 都可能部分平行于墙面。
    /// 选择投影更长（即更平行于墙面）的那个轴作为新 forward 基准，
    /// 可以确保角色"面朝的方向"在翻转后变化最小，避免180°突然掉头。
    /// </summary>
    private void FlipDirection(Vector3 wallNormal, Transform tr)
    {
        // 退化检查：如果当前 up 已经与目标法线一致，跳过计算
        // 0.001f 阈值避免浮点精度导致的无效重算
        float angle = Vector3.Angle(wallNormal, tr.up);
        if (angle < 0.001f) return;

        // 将角色的 forward 和 right 分别投影到以 wallNormal 为法线的平面上
        // ProjectOnPlane 的结果是原向量减去沿法线的分量，
        // 即"该轴在墙面上的有效朝向贡献"
        Vector3 projForward = Vector3.ProjectOnPlane(tr.forward, wallNormal);
        Vector3 projRight = Vector3.ProjectOnPlane(tr.right, wallNormal);

        // 比较两个投影的长度平方（避免开方，性能更优）
        // 投影越长 → 该轴越平行于墙面 → 越适合作为新 forward 的参考基准
        if (projForward.sqrMagnitude >= projRight.sqrMagnitude)
        {
            // 情况A：forward 在墙面上的投影占主导
            // 直接用投影后的 forward 作为新前向，wallNormal 作为新上向
            // LookRotation 会自动正交化，即使 projForward 不完全垂直于 wallNormal
            tr.rotation = Quaternion.LookRotation(projForward.normalized, wallNormal);
        }
        else
        {
            // 情况B：right 在墙面上的投影占主导
            // 例如角色侧身贴墙行走时，right 比 forward 更平行于墙面
            
            // ⚠️ 关键数学：Cross(right_proj, wallNormal) 得到新的 forward
            // 右手定则：右向量 × 上向量 = 前向量
            // 这确保了新坐标系仍然是合法的右手系
            Vector3 newForward = Vector3.Cross(projRight.normalized, wallNormal);
            
            tr.rotation = Quaternion.LookRotation(newForward, wallNormal);
        }
    }
}