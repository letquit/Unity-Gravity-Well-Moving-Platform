using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 提供辅助功能的静态类
/// </summary>
public static class Helpers
{
    /// <summary>
    /// 缓存WaitForSeconds对象的字典，用于避免重复创建相同等待时间的对象
    /// </summary>
    private static readonly Dictionary<float, WaitForSeconds> WaitForSeconds = new();

    /// <summary>
    /// 返回指定持续时间的WaitForSeconds对象
    /// </summary>
    /// <param name="seconds">等待的持续时间（秒）</param>
    /// <returns>WaitForSeconds对象</returns>
    public static WaitForSeconds GetWaitForSeconds(float seconds)
    {
        // 尝试从缓存中获取已存在的WaitForSeconds对象
        if (WaitForSeconds.TryGetValue(seconds, out var forSeconds)) return forSeconds;
        
        // 如果缓存中不存在，则创建新的WaitForSeconds对象并添加到缓存中
        var waitForSeconds = new WaitForSeconds(seconds);
        WaitForSeconds.Add(seconds, waitForSeconds);
        return WaitForSeconds[seconds];
    }
}