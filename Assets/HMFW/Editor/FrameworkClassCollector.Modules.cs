using System;
using HMFW.Core;

namespace HMFW.Editor
{
    /// <summary>登记需要在编辑器中收集子类的模块。</summary>
    internal sealed partial class FrameworkClassCollector
    {
        /// <summary>
        /// 每个模块一行，填写基类和运行时读取的清单名。清单名不能重复，不含目录和 .json 后缀。
        /// 清单统一保存完整类型名和程序集名。如何注册这些类型由各模块在运行时决定。
        /// </summary>
        private static readonly (Type BaseType, string FileName)[] _modules =
        {
            (typeof(UIBase), UIMgr.CLASS_DATA_FILE),
            (typeof(GameStateBase), GameFsmMgr.CLASS_DATA_FILE),
            (typeof(FsmState<>), FSM.CLASS_DATA_FILE),
        };
    }
}
