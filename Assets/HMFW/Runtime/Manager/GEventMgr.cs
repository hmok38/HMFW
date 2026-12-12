using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using EventInfo = HMFW.Core.EventInfo;

namespace HMFW
{
    /// <summary>按事件名管理全局监听，按注册顺序从后向前同步派发。</summary>
    public class GEventMgr : GEventMgrBase
    {
        // 只记录正在派发的事件。值为真时，最外层派发结束后需要清理已注销的记录。
        private readonly Dictionary<string, bool> _dispatchNeedsCleanup = new Dictionary<string, bool>();

        /// <summary>注册无参监听，重复注册不改变调用顺序。</summary>
        public override void Add(string key, Action func)
        {
            Add(key, func.Target, func.Method, 0);
        }

        /// <summary>注册接收一个参数的监听，重复注册不改变调用顺序。</summary>
        public override void Add<T1>(string key, Action<T1> func)
        {
            Add(key, func.Target, func.Method, 1);
        }

        /// <summary>注册接收两个参数的监听，重复注册不改变调用顺序。</summary>
        public override void Add<T1, T2>(string key, Action<T1, T2> func)
        {
            Add(key, func.Target, func.Method, 2);
        }

        /// <summary>注册接收三个参数的监听，重复注册不改变调用顺序。</summary>
        public override void Add<T1, T2, T3>(string key, Action<T1, T2, T3> func)
        {
            Add(key, func.Target, func.Method, 3);
        }

        /// <summary>注册接收四个参数的监听，重复注册不改变调用顺序。</summary>
        public override void Add<T1, T2, T3, T4>(string key, Action<T1, T2, T3, T4> func)
        {
            Add(key, func.Target, func.Method, 4);
        }

        protected virtual void Add(string key, object target, MethodInfo method, int paramNum)
        {
            if (!FuncMap.TryGetValue(key, out var list))
            {
                list = new List<EventInfo>();
                FuncMap[key] = list;
            }

            // 只用有效监听检查参数数量和重复注册，静态方法的目标可以为空。
            foreach (var listener in list)
            {
                if (listener.info == null)
                {
                    continue;
                }

                if (listener.ParamCount != paramNum)
                {
                    Debug.LogError(
                        $"监听GEventMgr事件:{key} 失败,参数数量不正确,新增函数参数:{paramNum}," +
                        $"原有函数:{listener.info},参数:{listener.ParamCount}");
                    return;
                }

                if (IsSameCallback(listener, target, method))
                {
                    return;
                }
            }

            // 不复用派发中清空的位置，避免新监听被尚未结束的循环调用。
            list.Add(new EventInfo { info = method, Target = target, ParamCount = paramNum });
        }

        /// <summary>立即注销无参监听，未注册时不做处理。</summary>
        public override void Remove(string key, Action func)
        {
            Remove(key, func.Target, func.Method, 0);
        }

        /// <summary>立即注销接收一个参数的监听，未注册时不做处理。</summary>
        public override void Remove<T1>(string key, Action<T1> func)
        {
            Remove(key, func.Target, func.Method, 1);
        }

        /// <summary>立即注销接收两个参数的监听，未注册时不做处理。</summary>
        public override void Remove<T1, T2>(string key, Action<T1, T2> func)
        {
            Remove(key, func.Target, func.Method, 2);
        }

        /// <summary>立即注销接收三个参数的监听，未注册时不做处理。</summary>
        public override void Remove<T1, T2, T3>(string key, Action<T1, T2, T3> func)
        {
            Remove(key, func.Target, func.Method, 3);
        }

        /// <summary>立即注销接收四个参数的监听，未注册时不做处理。</summary>
        public override void Remove<T1, T2, T3, T4>(string key, Action<T1, T2, T3, T4> func)
        {
            Remove(key, func.Target, func.Method, 4);
        }

        protected virtual void Remove(string key, object target, MethodInfo method, int paramNum)
        {
            if (!FuncMap.TryGetValue(key, out var list))
            {
                return;
            }

            for (var i = list.Count - 1; i >= 0; i--)
            {
                var listener = list[i];
                if (listener.ParamCount != paramNum || !IsSameCallback(listener, target, method))
                {
                    continue;
                }

                // 派发中只清空记录，保留各层循环正在使用的下标。
                if (_dispatchNeedsCleanup.ContainsKey(key))
                {
                    list[i] = default;
                    _dispatchNeedsCleanup[key] = true;
                }
                else
                {
                    list.RemoveAt(i);
                }

                return;
            }
        }

        private static bool IsSameCallback(EventInfo listener, object target, MethodInfo method)
        {
            return ReferenceEquals(listener.Target, target) && listener.info == method;
        }

        /// <summary>倒序通知本次派发开始时已注册且尚未注销的无参监听。</summary>
        public override void Trigger(string key)
        {
            TriggerFinal(key);
        }

        /// <summary>传入一个参数，倒序通知本轮仍有效的监听。</summary>
        public override void Trigger<T1>(string key, T1 t1)
        {
            TriggerFinal(key, t1);
        }

        /// <summary>传入两个参数，倒序通知本轮仍有效的监听。</summary>
        public override void Trigger<T1, T2>(string key, T1 t1, T2 t2)
        {
            TriggerFinal(key, t1, t2);
        }

        /// <summary>传入三个参数，倒序通知本轮仍有效的监听。</summary>
        public override void Trigger<T1, T2, T3>(string key, T1 t1, T2 t2, T3 t3)
        {
            TriggerFinal(key, t1, t2, t3);
        }

        /// <summary>传入四个参数，倒序通知本轮仍有效的监听。</summary>
        public override void Trigger<T1, T2, T3, T4>(string key, T1 t1, T2 t2, T3 t3, T4 t4)
        {
            TriggerFinal(key, t1, t2, t3, t4);
        }

        protected virtual void TriggerFinal(string key, params object[] objList)
        {
            if (!FuncMap.TryGetValue(key, out var list) || list.Count == 0)
            {
                return;
            }

            // 嵌套派发沿用同一事件的清理标记，每层从自己开始时的末尾倒序调用。
            var isOutermost = _dispatchNeedsCleanup.TryAdd(key, false);
            try
            {
                var paramCount = objList.Length;
                for (var i = list.Count - 1; i >= 0; i--)
                {
                    var listener = list[i];
                    if (listener.info == null)
                    {
                        continue;
                    }

                    if (listener.ParamCount != paramCount)
                    {
                        LogParameterCountError(key, paramCount, listener);
                        continue;
                    }

                    if (listener.Target == null && !listener.info.IsStatic)
                    {
                        continue;
                    }

                    // 回调可能注销自身，出错时仍用调用前的记录报告错误并继续通知其他监听。
                    try
                    {
                        listener.Trigger(objList);
                    }
                    catch (TargetParameterCountException)
                    {
                        LogParameterCountError(key, paramCount, listener);
                    }
                    catch (ArgumentException)
                    {
                        Debug.LogError($"触发GEventMgr事件:{key} 失败,参数类型错误 正确的函数参数为:{listener.info}");
                    }
                    catch (Exception e)
                    {
                        Debug.LogError($"触发GEventMgr事件:{key} 时出错: {e}");
                    }
                }
            }
            finally
            {
                // 只有该事件的最外层退出后才能移动记录，未发生注销时无需再次遍历。
                if (isOutermost)
                {
                    var needsCleanup = _dispatchNeedsCleanup[key];
                    _dispatchNeedsCleanup.Remove(key);
                    if (needsCleanup)
                    {
                        list.RemoveAll(listener => listener.info == null);
                    }
                }
            }
        }

        private static void LogParameterCountError(string key, int paramCount, EventInfo listener)
        {
            Debug.LogError(
                $"触发GEventMgr事件:{key} 失败,触发参数数量:{paramCount} 监听函数{listener.info} 的参数为{listener.ParamCount}个");
        }
    }

    /// <summary>提供全局事件的注册、注销和派发接口，支持零至四个参数。</summary>
    /// <remarks>
    /// 默认实现支持实例方法和静态方法。同一事件下，目标引用、方法和参数数量相同的监听只注册一次。
    /// 派发时后注册的监听先执行。注销立即生效，新增监听从下一次触发起生效，包括回调中的嵌套触发。
    /// </remarks>
    public abstract class GEventMgrBase
    {
        /// <summary>按事件名保存监听列表。默认实现派发期间以空记录标记已注销的监听。</summary>
        protected readonly Dictionary<string, List<EventInfo>> FuncMap = new Dictionary<string, List<EventInfo>>();

        /// <summary>为指定事件注册无参监听。</summary>
        public abstract void Add(string key, Action func);

        /// <summary>为指定事件注册接收一个参数的监听。</summary>
        public abstract void Add<T1>(string key, Action<T1> func);

        /// <summary>为指定事件注册接收两个参数的监听。</summary>
        public abstract void Add<T1, T2>(string key, Action<T1, T2> func);

        /// <summary>为指定事件注册接收三个参数的监听。</summary>
        public abstract void Add<T1, T2, T3>(string key, Action<T1, T2, T3> func);

        /// <summary>为指定事件注册接收四个参数的监听。</summary>
        public abstract void Add<T1, T2, T3, T4>(string key, Action<T1, T2, T3, T4> func);

        /// <summary>注销指定事件的无参监听。</summary>
        public abstract void Remove(string key, Action func);

        /// <summary>注销指定事件中接收一个参数的监听。</summary>
        public abstract void Remove<T1>(string key, Action<T1> func);

        /// <summary>注销指定事件中接收两个参数的监听。</summary>
        public abstract void Remove<T1, T2>(string key, Action<T1, T2> func);

        /// <summary>注销指定事件中接收三个参数的监听。</summary>
        public abstract void Remove<T1, T2, T3>(string key, Action<T1, T2, T3> func);

        /// <summary>注销指定事件中接收四个参数的监听。</summary>
        public abstract void Remove<T1, T2, T3, T4>(string key, Action<T1, T2, T3, T4> func);

        /// <summary>触发指定的无参事件。</summary>
        public abstract void Trigger(string key);

        /// <summary>触发指定事件并传递一个参数。</summary>
        public abstract void Trigger<T1>(string key, T1 t1);

        /// <summary>触发指定事件并传递两个参数。</summary>
        public abstract void Trigger<T1, T2>(string key, T1 t1, T2 t2);

        /// <summary>触发指定事件并传递三个参数。</summary>
        public abstract void Trigger<T1, T2, T3>(string key, T1 t1, T2 t2, T3 t3);

        /// <summary>触发指定事件并传递四个参数。</summary>
        public abstract void Trigger<T1, T2, T3, T4>(string key, T1 t1, T2 t2, T3 t3, T4 t4);
    }
}
