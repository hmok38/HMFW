using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using HMFW.Core;
using HMFW.Tools;
using UnityEngine;

namespace HMFW
{
    /// <summary>
    /// 游戏主逻辑状态机管理器
    /// </summary>
    public class GameFsmMgr : GameFsmMgrBase
    {
        /**状态字典 */
        protected readonly Dictionary<string, GameStateBase> StateMap = new Dictionary<string, GameStateBase>();

        /// <summary>是否正在切换游戏状态。切换期间暂停更新。</summary>
        public override bool BeStateChanging { get; protected set; }

        /// <summary>
        /// 旧状态开始退出前就指向目标状态，此时目标状态可能尚未执行 EnterState。
        /// 业务需要目标状态已就绪时，除了确认当前状态，还必须判断 <c>!BeStateChanging</c>。
        /// </summary>
        public override GameStateBase CurrentState { get; protected set; }

        /// <summary>本次切换开始退出的游戏状态，首次进入时为空。</summary>
        public override GameStateBase LastState { get; protected set; }

        public override GameStateBase RegState(string type)
        {
            if (type == null)
            {
                Debug.Log($"GameFsmManager RegState 不允许空类型");
                return null;
            }

            var stateType = GetStateType(type);
            return stateType == null ? null : RegState(stateType);
        }

        /// <summary>直接按类型注册状态，复用已有实例，不读取状态清单。</summary>
        public override GameStateBase RegState(Type type)
        {
            return GetStateInstance(type);
        }

        public override GameStateBase RegState<T>()
        {
            return this.RegState(typeof(T));
        }

        public override void ChangeState(string type, params object[] args)
        {
            var stateType = GetStateType(type);
            if (stateType != null) ChangeStateHandle(stateType, args).Forget();
        }


        public override void ChangeState<T>(params object[] args)
        {
            ChangeStateHandle(typeof(T), args).Forget();
        }

        public override void ChangeState(Type type, params object[] args)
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

            var previousState = CurrentState;
            GameStateBase nextState;
            bool waitingForEntry = false;
            var phase = "创建状态";
            BeStateChanging = true;
            try
            {
                nextState = GetStateInstance(type);
                if (nextState == null)
                {
                    return;
                }

                // 从退出回调开始就能查询目标；整个切换期间暂停状态更新。
                LastState = previousState;
                CurrentState = nextState;
                waitingForEntry = true;
                if (previousState != null)
                {
                    phase = "退出状态";
                    await previousState.LeaveState();
                    phase = "发送退出事件";
                    FW.GEventMgr.Trigger(OnLeaveStateInternal, previousState.GetType().Name);
                }

                phase = "进入状态";
                await nextState.EnterState(args);
                waitingForEntry = false;
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                throw new InvalidOperationException(
                    $"游戏状态机 {phase}失败，原状态 {previousState?.GetType()}，目标状态 {type}。", exception);
            }
            finally
            {
                // 退出或进入失败、取消时，不能让尚未进入的状态开始更新。
                if (waitingForEntry)
                {
                    CurrentState = null;
                }
                BeStateChanging = false;
            }

            // 本轮切换已结束，进入事件的监听者可以立即发起下一轮切换。
            try
            {
                FW.GEventMgr.Trigger(OnEnterStateInternal, nextState.GetType().Name);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                throw new InvalidOperationException(
                    $"游戏状态机发送进入事件失败，原状态 {previousState?.GetType()}，目标状态 {type}。", exception);
            }
        }

        public override GameStateBase GetStateInstance(string type)
        {
            var stateType = GetStateType(type);
            return stateType == null ? null : GetStateInstance(stateType);
        }

        public override T GetStateInstance<T>()
        {
            return GetStateInstance(typeof(T)) as T;
        }


        /// <summary>直接使用指定的状态类型获取或创建实例，不依赖清单中的其他类型。</summary>
        public override GameStateBase GetStateInstance(Type tp)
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

            if (!ClassDataUtility.CanCreateInstance(tp, typeof(GameStateBase)))
            {
                return null;
            }

            state = (GameStateBase)Activator.CreateInstance(tp);
            StateMap.Add(tp.Name, state);
            return state;
        }

        /// <summary>
        /// 按短类名检查当前游戏状态。切换期间查询目标状态也会返回 true。
        /// 业务需要确认已切换到该状态时，必须同时满足本方法返回 true 和 <c>!BeStateChanging</c>。
        /// </summary>
        public override bool CheckCurrentState(string type)
        {
            var state = CurrentState;
            return state != null && state.GetType().Name.Equals(type);
        }

        /// <summary>
        /// 按类型的短类名检查当前游戏状态。切换期间查询目标状态也会返回 true。
        /// 业务需要确认已切换到该状态时，必须同时满足本方法返回 true 和 <c>!BeStateChanging</c>。
        /// </summary>
        public override bool CheckCurrentState<T>()
        {
            return CheckCurrentState(typeof(T).Name);
        }

        internal const string CLASS_DATA_FILE = "HMFWGameStateClassData";
        private bool _initializingStateNames;
        protected Dictionary<string, string> StateClassNames;
        protected readonly Dictionary<string, Type> StateTypes = new Dictionary<string, Type>();

        protected virtual Type GetStateType(string typeName)
        {
            LoadStateClassNames();
            if (StateClassNames == null || typeName == null)
            {
                return null;
            }
            if (StateTypes.TryGetValue(typeName, out var type))
            {
                return type;
            }
            if (!StateClassNames.TryGetValue(typeName, out var name))
            {
                Debug.LogError($"未找到游戏状态“{typeName}”，请检查短类名并运行「{ClassDataUtility.Menu}」。");
                return null;
            }
            if (name == null)
            {
                Debug.LogError($"游戏状态短名“{typeName}”重复，无法按名称选择状态。");
                return null;
            }

            type = AddStateType(typeName, name);
            if (type == null)
            {
                Debug.LogError($"无法解析游戏状态“{name}”，请检查程序集是否已加载及状态基类是否正确。");
            }
            return type;
        }

        // 自动初始化仍经过自定义管理器的 ReloadClassData。默认实现先建名称索引，按需解析状态。
        private void LoadStateClassNames()
        {
            if (StateClassNames != null || _initializingStateNames) return;
            _initializingStateNames = true;
            try { ReloadClassData(); }
            finally { _initializingStateNames = false; }
        }

        /// <summary>检查已知的游戏状态类名，只解析尚未登记的状态。</summary>
        public override void ReloadClassData()
        {
            PrepareStateClassNames();
            if (_initializingStateNames) return;
            foreach (var pair in StateClassNames)
            {
                if (pair.Value != null && !StateTypes.ContainsKey(pair.Key))
                    AddStateType(pair.Key, pair.Value);
            }
        }

        private void PrepareStateClassNames()
        {
            if (StateClassNames != null) return;
            StateClassNames = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var name in ClassDataUtility.LoadTypeNames(CLASS_DATA_FILE))
            {
                var shortName = ClassDataUtility.GetShortTypeName(name);
                if (StateClassNames.TryAdd(shortName, name)) continue;
                var existing = StateClassNames[shortName];
                if (existing == null || existing == name) continue;
                Debug.LogError($"游戏状态短名“{shortName}”重复：{existing} 和 {name}。");
                StateClassNames[shortName] = null;
            }
        }

        /// <summary>补充按短名查找的游戏状态类型，保留已有注册及状态实例。</summary>
        public override void AddClassNames(IEnumerable<string> names)
        {
            PrepareStateClassNames();
            foreach (var name in ClassDataUtility.NormalizeClassNames(names))
                AddStateType(ClassDataUtility.GetShortTypeName(name), name);
        }

        /// <summary>扫描当前已加载的程序集，补充 GameStateBase 的具体子类。</summary>
        public override void ScanAndAddClasses()
        {
            PrepareStateClassNames();
            foreach (var type in ClassDataUtility.ScanSubclasses(typeof(GameStateBase)))
                AddStateType(type.Name, ClassDataUtility.GetTypeName(type), type);
        }

        private Type AddStateType(string shortName, string name, Type type = null)
        {
            if (StateTypes.TryGetValue(shortName, out var registered))
            {
                if (ClassDataUtility.GetTypeName(registered) == name) return registered;
                Debug.LogError($"游戏状态短名“{shortName}”冲突，保留 {registered}，跳过 {name}。");
                return null;
            }
            bool listed = StateClassNames.TryGetValue(shortName, out var existing);
            if (listed && existing != name)
            {
                Debug.LogError($"游戏状态短名“{shortName}”冲突，已有 {existing ?? "多个母包类型"}，跳过 {name}。");
                return null;
            }
            type ??= ClassDataUtility.ResolveType(name);
            if (type != null && !type.IsSubclassOf(typeof(GameStateBase)))
            {
                Debug.LogError($"“{name}”没有继承 GameStateBase。");
                return null;
            }
            // 名称索引也保存尚未加载的类名，等 DLL 就绪后再登记 Type。
            if (!listed) StateClassNames.Add(shortName, name);
            if (type != null) StateTypes.Add(shortName, type);
            return type;
        }

        protected override void Update()
        {
            if (CurrentState != null && !this.BeStateChanging)
            {
                CurrentState.OnUpdate();
            }
        }
    }


    /// <summary>
    /// 游戏状态机-负责游戏整体状态管理的有限状态机基类
    /// </summary>
    public abstract class GameFsmMgrBase : MonoBehaviour
    {
        /// <summary>
        /// 旧状态完成 LeaveState 后发送的事件名。参数为离开状态的短类名（string）。
        /// </summary>
        public readonly string OnLeaveStateEvent = OnLeaveStateInternal;

        /// <summary>
        /// 新状态成功完成 EnterState 并将 BeStateChanging 设为 false 后发送。参数为刚进入的状态短类名（string）。
        /// 监听者可以立即发起下一次切换，后续监听者应使用事件参数识别本次进入的状态。
        /// </summary>
        public readonly string OnEnterStateEvent = OnEnterStateInternal;

        /// <summary>
        /// 状态机发送离开通知时使用的事件名。
        /// </summary>
        protected const string OnLeaveStateInternal = "OnLeaveStateInternal";

        /// <summary>
        /// 状态机发送进入通知时使用的事件名。
        /// </summary>
        protected const string OnEnterStateInternal = "OnEnterStateInternal";

        private void Awake()
        {
            DontDestroyOnLoad(this);
        }

        /// <summary>
        /// 是否正在切换状态中
        /// </summary>
        public abstract bool BeStateChanging { get; protected set; }

        /// <summary>
        /// 默认管理器在旧状态开始退出前就指向目标状态，此时目标状态可能尚未执行 EnterState。
        /// 业务需要目标状态已就绪时，除了确认当前状态，还必须判断 <c>!BeStateChanging</c>。
        /// </summary>
        public abstract GameStateBase CurrentState { get; protected set; }

        /// <summary>本次切换开始退出的游戏状态，首次进入时为空。</summary>
        public abstract GameStateBase LastState { get; protected set; }

        /// <summary>在主线程重载当前管理器的游戏状态清单。不使用清单的管理器无需处理。</summary>
        public virtual void ReloadClassData()
        {
        }

        /// <summary>在主线程补充程序集限定的游戏状态类名。</summary>
        public virtual void AddClassNames(IEnumerable<string> names) { }

        /// <summary>在主线程扫描已加载的程序集，补充当前管理器支持的游戏状态类型。</summary>
        public virtual void ScanAndAddClasses() { }

        /**向状态管理机注册状态 */
        public abstract GameStateBase RegState(string type);

        /**向状态管理机注册状态 */
        public abstract GameStateBase RegState(Type type);

        /**向状态管理机注册状态 */
        public abstract GameStateBase RegState<T>() where T : GameStateBase, new();

        /// <summary>
        /// 改变游戏状态 注意:如果再次改变到当前状态会重走一次当前状态的流程
        /// </summary>
        /// <param name="type"></param>
        /// <param name="args"></param>
        /// <returns></returns>
        public abstract void ChangeState(string type, params object[] args);

        /// <summary>
        /// 改变游戏状态 注意:如果再次改变到当前状态会重走一次当前状态的流程
        /// </summary>
        /// <param name="args">要传入的参数</param>
        /// <typeparam name="T"></typeparam>
        public abstract void ChangeState<T>(params object[] args) where T : GameStateBase, new();

        /// <summary>
        /// 改变游戏状态 注意:如果再次改变到当前状态会重走一次当前状态的流程
        /// </summary>
        /// <param name="type"></param>
        /// <param name="args"></param>
        /// <returns></returns>
        public abstract void ChangeState(Type type, params object[] args);

        /// <summary>
        /// 获取游戏状态实例(没有话会自动创建)
        /// </summary>
        /// <param name="type"></param>
        /// <returns></returns>
        public abstract GameStateBase GetStateInstance(string type);

        /// <summary>
        /// 获取游戏状态实例(没有话会自动创建)
        /// </summary>
        /// <typeparam name="T"></typeparam>
        /// <returns></returns>
        public abstract T GetStateInstance<T>() where T : GameStateBase, new();

        /// <summary>
        /// 获取游戏状态
        /// </summary>
        /// <param name="tp"></param>
        /// <returns></returns>
        public abstract GameStateBase GetStateInstance(Type tp);

        /// <summary>
        /// 按短类名检查游戏状态。默认管理器在切换期间查询目标状态也会返回 true。
        /// 业务需要确认已切换到该状态时，必须同时满足本方法返回 true 和 <c>!BeStateChanging</c>。
        /// </summary>
        public abstract bool CheckCurrentState(string type);

        /// <summary>
        /// 按类型检查游戏状态。默认管理器在切换期间查询目标状态也会返回 true。
        /// 业务需要确认已切换到该状态时，必须同时满足本方法返回 true 和 <c>!BeStateChanging</c>。
        /// </summary>
        public abstract bool CheckCurrentState<T>() where T : GameStateBase;

        protected abstract void Update();
    }
}
