using System;
using System.Collections.Generic;
using System.Linq;
using Cysharp.Threading.Tasks;
using HMFW.Tools;
using UnityEngine;

namespace HMFW
{
    /// <summary>各宿主共享编辑器生成的状态清单，按状态短名查询。</summary>
    internal static class FSM
    {
        internal const string CLASS_DATA_FILE = "HMFWFsmStateClassData";
        private static ILookup<string, string> _stateNames;

        internal static ILookup<string, string> GetStateNames()
        {
            if (_stateNames == null)
            {
                _stateNames = ClassDataUtility.LoadTypeNames(CLASS_DATA_FILE)
                    .ToLookup(ClassDataUtility.GetShortTypeName, StringComparer.Ordinal);
            }
            return _stateNames;
        }
    }

    /// <summary>
    /// 在主线程管理宿主的状态。每个状态机独立缓存状态实例，宿主销毁时应调用 FsmOnDestroy。
    /// </summary>
    /// <typeparam name="T">宿主类型，可以是普通 C# 类。</typeparam>
    public class FSM<T> where T : class
    {
        private bool _isDestroyed;

        /// <summary>为指定宿主创建状态机。</summary>
        public FSM(T owner)
        {
            this.Owner = owner;
        }

        /// <summary>状态机宿主。销毁时保留到正在执行的状态回调结束，随后清空。</summary>
        public T Owner { get; private set; }

        /**状态字典 */
        protected readonly Dictionary<string, FsmState<T>> StateMap =
            new Dictionary<string, FsmState<T>>();

        /// <summary>是否正在创建、退出或进入状态。切换期间暂停更新和行为接口查询。</summary>
        public virtual bool BeStateChanging { get; protected set; }

        /// <summary>
        /// 旧状态开始退出前就指向目标状态，此时目标状态可能尚未执行 EnterState。
        /// 业务需要目标状态已就绪时，除了确认当前状态，还必须判断 <c>!BeStateChanging</c>。
        /// </summary>
        public virtual FsmState<T> CurrentState { get; protected set; }

        /// <summary>本次切换开始退出的状态，首次进入或销毁清理完成时为空。</summary>
        public virtual FsmState<T> LastState { get; protected set; }

        private FsmState<T> ReadyState => _isDestroyed || BeStateChanging ? null : CurrentState;

        /// <summary>按短类名注册状态。销毁后返回 null。</summary>
        public virtual FsmState<T> RegState(string type)
        {
            if (_isDestroyed)
            {
                return null;
            }

            if (string.IsNullOrEmpty(type))
            {
                Debug.Log($"FSM({typeof(T).Namespace}) RegState 不允许空类型");
                return null;
            }

            var stateType = GetStateType(type);
            return stateType == null ? null : RegState(stateType);
        }

        /// <summary>直接按类型注册状态，复用已有实例，不读取状态清单。销毁后返回 null。</summary>
        public virtual FsmState<T> RegState(Type type)
        {
            return GetStateInstance(type);
        }

        /// <summary>注册当前宿主的基础状态。销毁后返回 null。</summary>
        public virtual FsmState<T> RegState()
        {
            return this.RegState(typeof(FsmState<T>));
        }

        /// <summary>按短类名请求切换。重复切换会重新退出和进入，销毁后忽略请求。</summary>
        public virtual void ChangeState(string type, params object[] args)
        {
            if (_isDestroyed)
            {
                return;
            }

            var stateType = GetStateType(type);
            if (stateType != null)
            {
                ChangeStateHandle(stateType, args).Forget();
            }
        }

        /// <summary>按泛型请求切换。重复切换会重新退出和进入，销毁后忽略请求。</summary>
        public virtual void ChangeState<T2>(params object[] args) where T2 : FsmState<T>
        {
            ChangeStateHandle(typeof(T2), args).Forget();
        }

        /// <summary>按类型请求切换。重复切换会重新退出和进入，销毁后忽略请求。</summary>
        public virtual void ChangeState(Type type, params object[] args)
        {
            ChangeStateHandle(type, args).Forget();
        }

        private async UniTaskVoid ChangeStateHandle(Type type, params object[] args)
        {
            // 销毁后等待者可以独立结束，无需等业务回调返回。恢复时重新检查切换标记。
            while (!_isDestroyed && BeStateChanging)
            {
                await UniTask.WaitUntil(() => _isDestroyed || !BeStateChanging);
            }
            if (_isDestroyed)
            {
                return;
            }

            var previousState = CurrentState;
            // 销毁时只退出已进入且尚未开始退出的状态。
            var enteredState = previousState;
            var phase = "创建状态";
            BeStateChanging = true;
            try
            {
                // 创建失败时旧状态仍可运行。构造期间也可能由宿主同步发起销毁。
                var nextState = GetStateInstance(type);
                if (_isDestroyed || nextState == null)
                {
                    return;
                }

                // 先公开目标供业务查询，进入成功前暂停更新和行为接口。
                LastState = previousState;
                CurrentState = nextState;
                enteredState = null;
                if (previousState != null)
                {
                    phase = "退出状态";
                    await previousState.LeaveState();
                    if (_isDestroyed)
                    {
                        return;
                    }
                }

                phase = "进入状态";
                await nextState.EnterState(args);
                enteredState = nextState;
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                throw new InvalidOperationException(
                    $"宿主 {typeof(T)} {phase}失败，原状态 {previousState?.GetType()}，目标状态 {type}。", exception);
            }
            finally
            {
                if (enteredState == null)
                {
                    CurrentState = null;
                }
                BeStateChanging = false;
                if (_isDestroyed)
                {
                    FinishDestroyAsync(enteredState).Forget();
                }
            }
        }

        /// <summary>按短类名取得或创建实例，不代表状态已进入。销毁后返回 null。</summary>
        public virtual FsmState<T> GetStateInstance(string type)
        {
            if (_isDestroyed)
            {
                return null;
            }

            var stateType = GetStateType(type);
            return stateType == null ? null : GetStateInstance(stateType);
        }

        /// <summary>取得或创建当前宿主的状态实例，不代表状态已进入。销毁后返回 null。</summary>
        public virtual T2 GetStateInstance<T2>() where T2 : FsmState<T>
        {
            return GetStateInstance(typeof(T2)) as T2;
        }

        /// <summary>直接按类型取得或创建实例，不依赖清单。销毁后返回 null。</summary>
        public virtual FsmState<T> GetStateInstance(Type tp)
        {
            if (_isDestroyed)
            {
                return null;
            }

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
            if (_isDestroyed)
            {
                return null;
            }

            state.myFsm = this;
            StateMap.Add(tp.Name, state);
            return state;
        }

        /// <summary>
        /// 按短类名检查当前状态，销毁后返回 false。切换期间查询目标状态也会返回 true。
        /// 业务需要确认已切换到该状态时，必须同时满足本方法返回 true 和 <c>!BeStateChanging</c>。
        /// </summary>
        public virtual bool CheckCurrentState(string type)
        {
            var state = CurrentState;
            return !_isDestroyed && state != null && state.GetType().Name.Equals(type);
        }

        /// <summary>
        /// 按类型的短类名检查当前状态。切换期间查询目标状态也会返回 true。
        /// 业务需要确认已切换到该状态时，必须同时满足本方法返回 true 和 <c>!BeStateChanging</c>。
        /// </summary>
        public virtual bool CheckCurrentState<T2>() where T2 : FsmState<T>
        {
            return CheckCurrentState(typeof(T2).Name);
        }

        // 每种宿主共享待解析的名称和成功登记的类型，状态对象仍属于各个 FSM 实例。
        private static Dictionary<string, List<string>> _pendingStateNames;
        private static readonly Dictionary<string, Type> _stateTypes = new Dictionary<string, Type>();

        protected virtual Type GetStateType(string typeName)
        {
            LoadStateClassNames();
            if (typeName == null) return null;
            if (_stateTypes.TryGetValue(typeName, out var type)) return type;
            ResolvePendingStates(typeName);
            if (_stateTypes.TryGetValue(typeName, out type)) return type;
            Debug.LogError($"未找到宿主 {typeof(T)} 的状态“{typeName}”，请检查短类名、清单及程序集加载情况。");
            return null;
        }

        private void LoadStateClassNames()
        {
            if (_pendingStateNames != null) return;
            // 先准备空索引，扩展即可在初始化方法里直接调用 AddClassNames。
            _pendingStateNames = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            try
            {
                InitializeFsmClassData();
            }
            catch
            {
                _pendingStateNames = null;
                throw;
            }
        }

        /// <summary>按短名索引默认清单，首次查询时只解析同名候选。扩展可用 AddClassNames 提供自己的清单。</summary>
        protected virtual void InitializeFsmClassData()
        {
            foreach (var group in FSM.GetStateNames())
            {
                if (_pendingStateNames.TryAdd(group.Key, group.Distinct().ToList())) continue;
                AddStateClassNames(group);
            }
        }

        /// <summary>在主线程重试当前宿主尚未登记的状态，不触碰已登记的类型或实例。</summary>
        public virtual void ReloadClassData()
        {
            if (_isDestroyed) return;
            LoadStateClassNames();
            foreach (var shortName in _pendingStateNames.Keys.ToArray()) ResolvePendingStates(shortName);
        }

        /// <summary>立即补充当前宿主的状态，可以传入所有宿主共用的 FSM 清单。</summary>
        public virtual void AddClassNames(IEnumerable<string> names)
        {
            if (_isDestroyed) return;
            LoadStateClassNames();
            AddStateClassNames(ClassDataUtility.NormalizeClassNames(names));
        }

        /// <summary>扫描当前已加载的程序集，补充属于当前宿主的状态类型。</summary>
        public virtual void ScanAndAddClasses()
        {
            if (_isDestroyed) return;
            LoadStateClassNames();
            var scannedTypes = new Dictionary<string, Type>(StringComparer.Ordinal);
            foreach (var type in ClassDataUtility.ScanSubclasses(typeof(FsmState<T>)))
                scannedTypes.TryAdd(ClassDataUtility.GetTypeName(type), type);
            AddStateClassNames(scannedTypes.Keys, scannedTypes);
        }

        private static void AddStateClassNames(IEnumerable<string> names, Dictionary<string, Type> scannedTypes = null)
        {
            foreach (var group in names.Distinct(StringComparer.Ordinal).GroupBy(ClassDataUtility.GetShortTypeName))
            {
                var shortName = group.Key;
                IEnumerable<string> additions = group;
                if (_stateTypes.TryGetValue(shortName, out var registered))
                {
                    var registeredName = ClassDataUtility.GetTypeName(registered);
                    additions = group.Where(name => name != registeredName);
                    if (!additions.Any()) continue;
                }
                if (_pendingStateNames.TryGetValue(shortName, out var pending))
                {
                    if (pending == null) continue; // 同一宿主已有多个可用的同名候选。
                    // 重试会移除已解析的候选，先记下本批真正新增的名字。
                    additions = additions.Except(pending, StringComparer.Ordinal).ToArray();
                    ResolvePendingStates(shortName, scannedTypes);
                    if (_pendingStateNames.TryGetValue(shortName, out pending) && pending == null) continue;
                }
                foreach (var name in additions)
                {
                    var type = ResolveStateClassName(name, scannedTypes);
                    if (type == null)
                    {
                        if (!_pendingStateNames.TryGetValue(shortName, out pending))
                        {
                            pending = new List<string>();
                            _pendingStateNames.Add(shortName, pending);
                        }
                        pending.Add(name);
                    }
                    else if (type.IsSubclassOf(typeof(FsmState<T>)))
                    {
                        RegisterStateType(shortName, type);
                    }
                }
            }
        }

        private static Type ResolveStateClassName(string name, Dictionary<string, Type> scannedTypes)
        {
            if (scannedTypes != null && scannedTypes.TryGetValue(name, out var type)) return type;
            return ClassDataUtility.ResolveType(name);
        }

        private static void RegisterStateType(string shortName, Type type)
        {
            if (_stateTypes.TryAdd(shortName, type)) return;
            var registered = _stateTypes[shortName];
            if (registered != type)
                Debug.LogError($"宿主 {typeof(T)} 的状态短名“{shortName}”冲突，保留 {registered}，跳过 {ClassDataUtility.GetTypeName(type)}。");
        }

        private static void ResolvePendingStates(string shortName, Dictionary<string, Type> scannedTypes = null)
        {
            if (!_pendingStateNames.TryGetValue(shortName, out var names) || names == null) return;
            _stateTypes.TryGetValue(shortName, out var registered);
            var registeredName = registered == null ? null : ClassDataUtility.GetTypeName(registered);
            Type found = null;
            for (int i = names.Count - 1; i >= 0; i--)
            {
                var name = names[i];
                if (name == registeredName)
                {
                    names.RemoveAt(i);
                    continue;
                }
                var type = ResolveStateClassName(name, scannedTypes);
                if (type == null) continue;
                names.RemoveAt(i);
                if (!type.IsSubclassOf(typeof(FsmState<T>))) continue;
                if (registered != null)
                {
                    RegisterStateType(shortName, type);
                    continue;
                }
                if (found != null && found != type)
                {
                    Debug.LogError($"宿主 {typeof(T)} 的状态短名“{shortName}”重复：{ClassDataUtility.GetTypeName(found)} 和 {name}。");
                    _pendingStateNames[shortName] = null;
                    return;
                }
                found = type;
            }
            if (names.Count == 0) _pendingStateNames.Remove(shortName);
            if (found != null) _stateTypes.Add(shortName, found);
        }

        /// <summary>更新已就绪的当前状态。</summary>
        public virtual void FsmUpdate()
        {
            ReadyState?.OnUpdate();
        }

        /// <summary>在帧末更新已就绪的当前状态。</summary>
        public virtual void FsmLateUpdate()
        {
            ReadyState?.OnLateUpdate();
        }

        /// <summary>按固定时间步更新已就绪的当前状态。</summary>
        public virtual void FsmFixedUpdate()
        {
            ReadyState?.OnFixedUpdate();
        }

        /// <summary>
        /// 立即停止更新、接口查询和后续切换。重复调用无效，返回时异步清理可能尚未结束。
        /// 框架等待已开始的回调自行结束，业务状态负责取消自己的任务并释放部分初始化的资源。
        /// </summary>
        public virtual void FsmOnDestroy()
        {
            if (_isDestroyed)
            {
                return;
            }

            // 先禁止重入。切换期间由正在执行的流程决定哪个状态需要退出。
            _isDestroyed = true;
            var state = CurrentState;
            CurrentState = null;
            if (!BeStateChanging)
            {
                FinishDestroyAsync(state).Forget();
            }
        }

        private async UniTask FinishDestroyAsync(FsmState<T> state)
        {
            try
            {
                if (state != null)
                {
                    await state.LeaveState();
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                throw new InvalidOperationException($"宿主 {typeof(T)} 销毁时退出状态 {state?.GetType()} 失败。", exception);
            }
            finally
            {
                // 退出回调仍可通过 myFsm 访问宿主。回调结束后只清理本实例，不影响共享类型缓存。
                LastState = null;
                foreach (var entry in StateMap)
                {
                    entry.Value.myFsm = null;
                }
                StateMap.Clear();
                Owner = null;
            }
        }

        /// <summary>
        /// 获取当前状态支持的行为接口。切换中、已销毁、没有当前状态或不支持该接口时返回 null。
        /// 调用行为前应重新查询，框架无法撤销外部已保存的接口引用。
        /// </summary>
        public virtual InterfaceT GetCurrentStateInterface<InterfaceT>() where InterfaceT : class, IFsmInterfaceBase
        {
            return ReadyState as InterfaceT;
        }
    }

    /// <summary>
    /// 宿主的可复用状态。异步回调应在主线程结束，状态定义在宿主类内部时可直接访问宿主的私有成员。
    /// </summary>
    /// <typeparam name="T">宿主类</typeparam>
    public class FsmState<T> where T : class
    {
        /// <summary>所属状态机。销毁清理完成后解除绑定。</summary>
        public FSM<T> myFsm { get; set; }

        /// <summary>成功返回后状态才可用。失败或取消时应自行清理已申请的资源，框架不会补调退出。</summary>
        public virtual UniTask EnterState(params object[] args)
        {
            return default;
        }

        /// <summary>退出状态并释放本次进入所持有的资源。失败或取消后框架不会恢复更新或自动重试。</summary>
        public virtual UniTask LeaveState()
        {
            return default;
        }

        /// <summary>状态就绪后执行每帧更新。</summary>
        public virtual void OnUpdate()
        {
        }

        /// <summary>状态就绪后执行帧末更新。</summary>
        public virtual void OnLateUpdate()
        {
        }

        /// <summary>状态就绪后执行固定时间步更新。</summary>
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
