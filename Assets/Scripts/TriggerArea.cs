using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 触发器区域状态追踪器
/// 
/// 设计定位：纯数据组件，不包含任何业务逻辑
/// 职责边界：仅负责"谁在区域内"的实时状态维护
/// 
/// 典型消费者：
/// - GravityWell：每帧遍历 RigidBodies 施加径向引力
/// - MovingPlatform：对区域内刚体施加相对速度
/// - AreaEffect：对区域内对象施加持续力场/伤害/Buff
/// 
/// ⚠️ 前提条件：
/// 1. 本 GameObject 的 Collider 必须勾选 Is Trigger
/// 2. Physics Matrix 中相关 Layer 必须启用 Trigger 交互
/// </summary>
public class TriggerArea : MonoBehaviour
{
    /// <summary>
    /// 内部可变列表：存储当前区域内的所有刚体引用
    /// 
    /// 为什么用 List 而非 HashSet？
    /// - OnTriggerEnter/Exit 是低频事件（相对于每帧物理更新）
    /// - 消费者通常需要遍历全部元素，List 的内存连续性优于 HashSet
    /// - 区域内刚体数量通常较少（<50），Remove 的 O(n) 开销可忽略
    /// 
    /// ⚠️ 注意：同一刚体的多个 Collider 进入时会被重复添加
    /// 若需去重，应改用 HashSet<Rigidbody> 或在 Add 前 Contains 检查
    /// </summary>
    private readonly List<Rigidbody> rigidBodies = new();
    
    /// <summary>
    /// 只读公开接口：防止外部消费者意外修改内部状态
    /// 
    /// IReadOnlyList<T> 的优势：
    /// - 编译期阻止 Add/Remove/Clear 等写操作
    /// - 无需每次访问时创建新的 ReadOnlyCollection 包装器（零分配）
    /// - 支持 foreach 和索引访问，消费者使用体验与 List 一致
    /// </summary>
    public IReadOnlyList<Rigidbody> RigidBodies => rigidBodies;

    /// <summary>
    /// 刚体进入触发器时注册
    /// 
    /// col.attachedRigidbody vs col.GetComponent<Rigidbody>()：
    /// attachedRigidbody 是 C++ 层缓存的直接引用，O(1) 零分配；
    /// GetComponent 需要遍历组件列表，有额外开销和潜在 GC。
    /// 在物理回调中始终优先使用 attachedRigidbody。
    /// </summary>
    private void OnTriggerEnter(Collider col)
    {
        if (col.attachedRigidbody != null)
        {
            rigidBodies.Add(col.attachedRigidbody);
        }
    }

    /// <summary>
    /// 刚体离开触发器时注销
    /// 
    /// ⚠️ List.Remove 的行为：
    /// - 线性搜索第一个匹配项并移除，O(n)
    /// - 若存在重复项（多Collider刚体），只移除第一个
    /// - 若对象已被销毁变为 null，Remove(null) 会移除第一个 null 槽位
    /// </summary>
    private void OnTriggerExit(Collider col)
    {
        if (col.attachedRigidbody != null)
        {
            rigidBodies.Remove(col.attachedRigidbody);
        }
    }
}