# HMFW 项目协作说明

<!-- MyAICoding-project:begin -->
处理本项目 Unity 任务前，必须完整读取并遵循 [MyAiCoding 项目协作规则](docs/MyAiCodingProject.md)；当前聊天已完整读取且文件未变时无需重复加载。
<!-- MyAICoding-project:end -->

## 工程入口

- 仓库根目录也是 Unity 工程根目录。[ProjectVersion.txt](ProjectSettings/ProjectVersion.txt) 记录的 Unity 版本为 2022.3.31f1。框架以 [com.hm.hmfw](Assets/HMFW/package.json) 提供，运行时代码、编辑器工具和可导入示例分别位于该包的 `Runtime/`、`Editor/` 和 `Samples~/`。
- [FW](Assets/HMFW/Runtime/FW.cs) 提供框架模块入口。`FW.UIMgr.OpenUI` 打开界面，[AssetsMgr.LoadAsync<T>](Assets/HMFW/Runtime/Manager/AssetsMgr.cs) 调用 HMAddressableManager 并返回 UniTask，[ObjectPoolMgr.InitPool<T>](Assets/HMFW/Runtime/Manager/ObjectPoolMgr.cs) 接收对象创建函数。模块用法和框架子类清单的生成步骤见 [README](README.md)。
- [SampleURP 的 AppStart.Awake](Assets/HMFW/Samples~/SampleURP/AppStart.cs) 调用 `FW.GameFsmMgr.ChangeState<GameStateSampleInit>()` 进入示例初始状态。[FWExtend](Assets/HMFW/Samples~/SampleURP/FWExtend.cs) 演示如何通过 `FW.CustomAPI` 访问自定义模块。
