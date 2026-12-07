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

        // 场景测试脚本在新场景 Start 时通过 CheckCurrentState 判断是否已在切换到该场景。
        private GameStateBase _targetState;

        /// <summary>是否正在切换游戏状态。切换期间暂停更新。</summary>
        public override bool BeStateChanging { get; protected set; }

        /// <summary>成功进入且尚未开始退出的游戏状态。退出或进入失败后为空。</summary>
        public override GameStateBase CurrentState { get; protected set; }

        /// <summary>最近一次成功退出的游戏状态，尚未成功退出过状态时为空。</summary>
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
            var phase = "创建状态";
            BeStateChanging = true;
            try
            {
                // 创建失败时保留旧状态。目标仅用于查询，进入成功前不能执行更新。
                var nextState = GetStateInstance(type);
                if (nextState == null)
                {
                    return;
                }

                _targetState = nextState;
                CurrentState = null;
                if (previousState != null)
                {
                    phase = "退出状态";
                    await previousState.LeaveState();
                    LastState = previousState;
                    phase = "发送退出事件";
                    FW.GEventMgr.Trigger(OnLeaveStateInternal, previousState.GetType().Name);
                }

                // 先记录成功结果再通知监听者，进入失败时保持当前状态为空。
                phase = "进入状态";
                await nextState.EnterState(args);
                CurrentState = nextState;
                phase = "发送进入事件";
                FW.GEventMgr.Trigger(OnEnterStateInternal, nextState.GetType().Name);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                throw new InvalidOperationException(
                    $"游戏状态机 {phase}失败，原状态 {previousState?.GetType()}，目标状态 {type}。", exception);
            }
            finally
            {
                _targetState = null;
                BeStateChanging = false;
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

        /// <summary>按短类名检查当前状态，切换期间优先匹配目标状态，避免场景测试脚本重复加载。</summary>
        public override bool CheckCurrentState(string type)
        {
            var state = _targetState ?? CurrentState;
            return state != null && state.GetType().Name.Equals(type);
        }

        /// <summary>按类型的短类名检查当前状态或正在切换的目标。匹配不代表已进入完成。</summary>
        public override bool CheckCurrentState<T>()
        {
            return CheckCurrentState(typeof(T).Name);
        }

        internal const string CLASS_DATA_FILE = "HMFWGameStateClassData";
        protected Dictionary<string, string> StateClassNames;
        protected readonly Dictionary<string, Type> StateTypes = new Dictionary<string, Type>();

        protected virtual Type GetStateType(string typeName)
        {
            // 首次按名查询才建索引。目标程序集尚未加载时不缓存失败结果。
            if (StateClassNames == null)
            {
                ReloadClassData();
            }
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

            type = ClassDataUtility.ResolveType(name);
            if (type == null || !type.IsSubclassOf(typeof(GameStateBase)))
            {
                Debug.LogError($"无法解析游戏状态“{name}”，请检查程序集是否已加载及状态基类是否正确。");
                return null;
            }
            StateTypes.Add(typeName, type);
            return type;
        }

        /// <summary>重读游戏状态清单，保留当前状态和已创建的状态实例。</summary>
        public override void ReloadClassData()
        {
#if UNITY_EDITOR
            if (StateClassNames == null)
            {
                FW.EditorClassDataEvents.Track(this, static manager =>
                {
                    manager.StateClassNames = null;
                    manager.StateTypes.Clear();
                });
            }
#endif
            StateTypes.Clear();
            StateClassNames = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var name in ClassDataUtility.LoadTypeNames(CLASS_DATA_FILE))
            {
                var shortName = ClassDataUtility.GetShortTypeName(name);
                if (!StateClassNames.TryAdd(shortName, name) && StateClassNames[shortName] != null)
                {
                    Debug.LogError($"游戏状态短名“{shortName}”重复：{StateClassNames[shortName]} 和 {name}。");
                    // 保留冲突标记，避免按清单顺序误选一个状态。其他短名仍可正常查询。
                    StateClassNames[shortName] = null;
                }
            }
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
        /// 新状态完成 EnterState 后发送的事件名。参数为进入状态的短类名（string）。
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

        /// <summary>成功进入且尚未开始退出的游戏状态。没有可用状态时为空。</summary>
        public abstract GameStateBase CurrentState { get; protected set; }

        /// <summary>最近一次成功退出的游戏状态，尚未成功退出过状态时为空。</summary>
        public abstract GameStateBase LastState { get; protected set; }

        /// <summary>在主线程重载当前管理器的游戏状态清单。不使用清单的管理器无需处理。</summary>
        public virtual void ReloadClassData()
        {
        }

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

        /// <summary>按短类名检查游戏状态。默认管理器也匹配正在切换的目标，不表示进入已完成。</summary>
        public abstract bool CheckCurrentState(string type);

        /// <summary>按类型检查游戏状态。默认管理器也匹配正在切换的目标，不表示进入已完成。</summary>
        public abstract bool CheckCurrentState<T>() where T : GameStateBase;

        protected abstract void Update();
    }
}
