using System;
using System.Collections.Generic;
using System.Linq;
using Cysharp.Threading.Tasks;
using HMFW.Tools;
using UnityEngine;

namespace HMFW
{
    /// <summary>各宿主共享状态名称清单，同一短名可以对应不同宿主的状态。</summary>
    internal static class FSM
    {
        internal const string CLASS_DATA_FILE = "HMFWFsmStateClassData";
        private static ILookup<string, string> _stateNames;

        internal static ILookup<string, string> GetStateNames(bool reload)
        {
            if (reload || _stateNames == null)
            {
#if UNITY_EDITOR
                if (_stateNames == null)
                {
                    FW.EditorClassDataEvents.Invalidated += static () => _stateNames = null;
                }
#endif
                _stateNames = ClassDataUtility.LoadTypeNames(CLASS_DATA_FILE)
                    .ToLookup(ClassDataUtility.GetShortTypeName, StringComparer.Ordinal);
            }
            return _stateNames;
        }
    }

    /// <summary>
    /// 狀態機,T為宿主類型,狀態類必須繼承 FsmState&lt;T&gt; 將狀態定義在宿主類之内,可以直接訪問宿主類的所有內容
    /// </summary>
    /// <typeparam name="T">宿主類</typeparam>
    public class FSM<T> where T : class
    {
        public FSM(T owner)
        {
            this.Owner = owner;
        }

        public T Owner { get; private set; }

        /**状态字典 */
        protected readonly Dictionary<string, FsmState<T>> StateMap =
            new Dictionary<string, FsmState<T>>();

        public virtual bool BeStateChanging { get; protected set; }
        public virtual FsmState<T> CurrentState { get; protected set; }
        public virtual FsmState<T> LastState { get; protected set; }

        public virtual FsmState<T> RegState(string type)
        {
            if (string.IsNullOrEmpty(type))
            {
                Debug.Log($"FSM({typeof(T).Namespace}) RegState 不允许空类型");
                return null;
            }

            var stateType = GetStateType(type);
            return stateType == null ? null : RegState(stateType);
        }

        /// <summary>直接按类型注册状态，复用已有实例，不读取状态清单。</summary>
        public virtual FsmState<T> RegState(Type type)
        {
            return GetStateInstance(type);
        }

        public virtual FsmState<T> RegState()
        {
            return this.RegState(typeof(FsmState<T>));
        }

        public virtual void ChangeState(string type, params object[] args)
        {
            var stateType = GetStateType(type);
            if (stateType != null) ChangeStateHandle(stateType, args).Forget();
        }


        public virtual void ChangeState<T2>(params object[] args) where T2 : FsmState<T>
        {
            ChangeStateHandle(typeof(T2), args).Forget();
        }

        public virtual void ChangeState(Type type, params object[] args)
        {
            ChangeStateHandle(type, args).Forget();
        }

        private async UniTaskVoid ChangeStateHandle(Type type, params object[] args)
        {
            // 等待上一次切换结束。多个等待者恢复时仍需依次检查切换标记。
            while (BeStateChanging)
            {
                await UniTask.WaitUntil(() => !BeStateChanging);
            }

            BeStateChanging = true;
            try
            {
                // 实例创建成功后再更新当前状态，保持原有的退出、进入回调顺序。
                var nextState = GetStateInstance(type);
                if (nextState == null)
                {
                    return;
                }

                LastState = CurrentState;
                CurrentState = nextState;
                if (LastState != null)
                {
                    await LastState.LeaveState();
                }

                await CurrentState.EnterState(args);
            }
            finally
            {
                // 构造函数或状态回调抛出异常时也要允许下一次切换。
                BeStateChanging = false;
            }
        }

        public virtual FsmState<T> GetStateInstance(string type)
        {
            var stateType = GetStateType(type);
            return stateType == null ? null : GetStateInstance(stateType);
        }

        /// <summary>按状态类型获取或创建实例，状态必须属于当前宿主。</summary>
        public virtual T2 GetStateInstance<T2>() where T2 : FsmState<T>
        {
            return GetStateInstance(typeof(T2)) as T2;
        }

        /// <summary>直接使用指定的状态类型获取或创建实例，不依赖清单中的其他类型。</summary>
        public virtual FsmState<T> GetStateInstance(Type tp)
        {
            // 状态实例只归当前状态机所有，清单重载时继续复用。
            if (tp == null)
            {
                Debug.LogError("传入的状态类型为空。");
                return null;
            }
            if (StateMap.TryGetValue(tp.Name, out var state))
            {
                if (state.GetType() != tp)
                {
                    Debug.LogError($"状态短名重复：{ClassDataUtility.GetTypeName(state.GetType())} 和 {ClassDataUtility.GetTypeName(tp)}。");
                    return null;
                }
                return state;
            }

            if (!ClassDataUtility.CanCreateInstance(tp, typeof(FsmState<T>)))
            {
                return null;
            }

            state = (FsmState<T>)Activator.CreateInstance(tp);
            state.myFsm = this;
            StateMap.Add(tp.Name, state);
            return state;
        }

        public virtual bool CheckCurrentState(string type)
        {
            return this.CurrentState != null && (this.CurrentState).GetType().Name.Equals(type);
        }

        public virtual bool CheckCurrentState<T2>() where T2 : FsmState<T>
        {
            return CheckCurrentState(typeof(T2).Name);
        }

        // 同一宿主共享解析成功的类型，各状态机实例独立保存状态对象。
        private static ILookup<string, string> _stateClassNames;
        private static readonly Dictionary<string, Type> _stateTypes = new Dictionary<string, Type>();

        protected virtual Type GetStateType(string typeName)
        {
            if (_stateClassNames == null)
            {
                InitializeFsmClassData();
            }
            if (_stateClassNames == null || typeName == null)
            {
                return null;
            }
            if (_stateTypes.TryGetValue(typeName, out var type))
            {
                return type;
            }

            // 只解析同名候选。通过闭合泛型基类判断宿主，也能匹配间接继承的状态。
            foreach (var name in _stateClassNames[typeName])
            {
                var candidate = ClassDataUtility.ResolveType(name);
                if (candidate == null || !candidate.IsSubclassOf(typeof(FsmState<T>)))
                {
                    continue;
                }
                if (type != null)
                {
                    Debug.LogError($"宿主 {typeof(T)} 的状态短名“{typeName}”重复：{ClassDataUtility.GetTypeName(type)} 和 {name}。");
                    return null;
                }
                type = candidate;
            }
            if (type == null)
            {
                Debug.LogError($"未找到宿主 {typeof(T)} 的状态“{typeName}”，请检查短类名、清单及程序集加载情况。");
                return null;
            }

            _stateTypes.Add(typeName, type);
            return type;
        }

        /// <summary>首次按名称查询时复用已读取的 FSM 清单。</summary>
        protected virtual void InitializeFsmClassData()
        {
            LoadFsmStates(reload: false);
        }

        /// <summary>在主线程重读 FSM 清单，清除当前宿主的类型缓存，保留各实例的状态对象。</summary>
        public virtual void ReloadClassData()
        {
            LoadFsmStates(reload: true);
        }

        private static void LoadFsmStates(bool reload)
        {
#if UNITY_EDITOR
            if (_stateClassNames == null)
            {
                FW.EditorClassDataEvents.Invalidated += static () =>
                {
                    _stateClassNames = null;
                    _stateTypes.Clear();
                };
            }
#endif
            _stateTypes.Clear();
            _stateClassNames = FSM.GetStateNames(reload);
        }

        public virtual void FsmUpdate()
        {
            if (CurrentState != null && !this.BeStateChanging)
            {
                CurrentState.OnUpdate();
            }
        }

        public virtual void FsmLateUpdate()
        {
            if (CurrentState != null && !this.BeStateChanging)
            {
                CurrentState.OnLateUpdate();
            }
        }

        public virtual void FsmFixedUpdate()
        {
            if (CurrentState != null && !this.BeStateChanging)
            {
                CurrentState.OnFixedUpdate();
            }
        }

        /// <summary>
        /// 状态机销毁时调用,用來將当前状态退出操作
        /// </summary>
        public virtual void FsmOnDestroy()
        {
            if (CurrentState != null)
            {
                CurrentState.LeaveState().Forget();
            }
        }

        /// <summary>
        /// 获取当前状态的某个接口(如受击),如果返回null代表这个状态不支持这个接口(如无敌状态不支持受击)
        /// </summary>
        /// <typeparam name="InterfaceT"></typeparam>
        /// <returns></returns>
        public virtual InterfaceT GetCurrentStateInterface<InterfaceT>() where InterfaceT : class, IFsmInterfaceBase
        {
            if (this.CurrentState is InterfaceT state)
            {
                return state;
            }

            return null;
        }
    }

    /// <summary>
    /// 状态类,T为宿主类类型,将状态类定义在宿主类之類,可以直接訪問宿主類的所有內容
    /// </summary>
    /// <typeparam name="T">宿主类</typeparam>
    public class FsmState<T> where T : class
    {
        public FSM<T> myFsm { get; set; }

        public virtual UniTask EnterState(params object[] args)
        {
            return default;
        }

        public virtual UniTask LeaveState()
        {
            return default;
        }

        public virtual void OnUpdate()
        {
        }

        public virtual void OnLateUpdate()
        {
        }

        public virtual void OnFixedUpdate()
        {
        }
    }

    /// <summary>
    /// fsm的接口类型,用來約束fsmState上要实现的功能接口的定义
    /// </summary>
    public interface IFsmInterfaceBase
    {
    }
}
