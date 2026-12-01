using System;
using System.Collections.Generic;
using Cysharp.Threading.Tasks;
using HMFW.Core;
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

        public override bool BeStateChanging { get; protected set; }
        public override GameStateBase CurrentState { get; protected set; }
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

        public override GameStateBase RegState(Type type)
        {
            if (type == null)
            {
                Debug.Log($"GameFsmManager RegState 不允许空类型");
                return null;
            }


            if (!EnsureStateTypes()) return null;
            if (this.StateMap.TryGetValue(type.Name, out var state)) return state;

            var obj = Activator.CreateInstance(type) as GameStateBase;
            if (obj == null)
            {
                Debug.Log($"GameFsmManager RegState {type.Name} 类型未继承于GameStateBase");
                return null;
            }


            this.StateMap.Add(type.Name, obj);
            return obj;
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
            if (!EnsureStateTypes()) return;

            CheckBeChanging:
            if (this.BeStateChanging)
            {
                await UniTask.WaitUntil(() => !this.BeStateChanging); //等待上一次切换结束后再切换
                goto CheckBeChanging;
            }

            this.BeStateChanging = true;
            var stateTemp = this.GetStateInstance(type);

            if (stateTemp != null)
            {
                this.LastState = this.CurrentState;

                this.CurrentState = stateTemp;
                // 首次进入时没有旧状态。之后每个状态回调完成后，再通知监听者。
                if (this.LastState != null)
                {
                    await this.LastState.LeaveState();
                    FW.GEventMgr.Trigger(GameFsmMgr.OnLeaveStateInternal, this.LastState.GetType().Name);
                }

                await this.CurrentState.EnterState(args);
                FW.GEventMgr.Trigger(GameFsmMgr.OnEnterStateInternal, this.CurrentState.GetType().Name);
                this.BeStateChanging = false;
            }
            else
            {
                Debug.LogError("状态切换失败:" + type.Name);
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


        public override GameStateBase GetStateInstance(Type tp)
        {
            if (!EnsureStateTypes()) return null;
            if (this.StateMap.TryGetValue(tp.Name, out var instance)) return instance;
            var clasT = Activator.CreateInstance(tp);
            this.StateMap.Add(tp.Name, clasT as GameStateBase);

            return this.StateMap[tp.Name];
        }

        public override bool CheckCurrentState(string type)
        {
            return this.CurrentState != null && (this.CurrentState).GetType().Name.Equals(type);
        }

        public override bool CheckCurrentState<T>()
        {
            return CheckCurrentState(typeof(T).Name);
        }

        private Dictionary<string, Type> _allGameStateTypes;
        private int _classDataVersion = -1;

        private bool EnsureStateTypes()
        {
            if (_classDataVersion != Tools.FrameworkClassData.Version)
            {
                UITypeDataInit();
                _classDataVersion = Tools.FrameworkClassData.Version;
            }
            return _allGameStateTypes != null;
        }

        protected virtual Type GetStateType(string typeName)
        {
            if (!EnsureStateTypes()) return null;
            if (typeName != null && _allGameStateTypes.TryGetValue(typeName, out var type)) return type;
            Debug.LogError($"未找到名为 {typeName} 的状态，请检查类名并运行「{Tools.FrameworkClassData.Menu}」。");
            return null;
        }

        protected virtual void UITypeDataInit()
        {
            _allGameStateTypes = Tools.FrameworkClassData.GetTypes(Tools.FrameworkClassData.GameStates, typeof(GameStateBase));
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

        /**当前状态 */
        public abstract GameStateBase CurrentState { get; protected set; }

        /**上一个状态 */
        public abstract GameStateBase LastState { get; protected set; }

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

        /**检查当前游戏状态是不是参数传入的状态 */
        public abstract bool CheckCurrentState(string type);

        /**检查当前游戏状态是不是参数传入的状态 */
        public abstract bool CheckCurrentState<T>() where T : GameStateBase;

        protected abstract void Update();
    }
}