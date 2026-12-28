# HMFW Unity游戏开发框架

***

## 框架简介

> * 为小型开发团队准备的高性能高扩展的多人协作游戏开发框架
>* 整体游戏采用有限状态机控制游戏的各阶段,逻辑清晰,各阶段互相解耦
>* 各阶段使用不同场景(scene)开发,满足多小组同时开发,依赖最小化
>* 各功能模块接口统一,但又可方便的自行扩展接口

***

### 框架的使用

> * 本包依赖`https://github.com/Cysharp/UniTask.git?path=src/UniTask/Assets/Plugins/UniTask`
>* 本包依赖`https://github.com/hmok38/hmaddressable.git?path=Assets/HMAddressable`
>* 请先到UnityPackageManager中安装以上2个依赖
>* 然后在UnityPackageManager中安装本包:`https://github.com/hmok38/HMFW.git?path=Assets/HMFW`
>* 命名空间HMFW,模块统一访问接口 "`FW.`" 和自定义模块 "`FW.CustomAPI.`"
>* 按照规范增加新模块或者扩展旧模块可以非常方便的让业务层访问并统一接口,当需要更换插件或者修改逻辑时,业务层逻辑基本不用修改,本框架也无需更新和修改
>* 模块的扩展和增加新模块的方式请参考示例中的 **`Assets/HMFW/Samples/SampleURP/FWExtend.cs`** 类

***

### 现有功能模块[README.md](README.md)

> 1. 游戏逻辑控制器(GameFsmMgr),访问接口 `FW.GameFsmMgr`
>2. 全局框架数据类（FWData）,访问接口 `FW.FWData`
>3. 资源管理器(AssetsMgr),访问接口 `FW.AssetsMgr`
>4. UI管理器(UIMgr),访问接口 `FW.UIMgr` _**支持对FairyGUI的扩展,请安装示例:`FairyGUIExtention`**_
>5. 全局事件管理器(GEventMgr),访问接口 `FW.GEventMgr`
>6. 全局数据管理器(GDataMgr),访问接口 `FW.GDataMgr`
>7. 音频管理器(AudioMgr),访问接口 `FW.AudioMgr`
>8. 音频管理器(ObjectPoolMgr),访问接口 `FW.ObjectPoolMgr`
>9. 返回键队列管理器(BackBtnQueueMgr),访问接口 `FW.BackBtnQueueMgr`
    _**按返回键按队列关闭UI或者调用Func,UI系统自动支持**_
>10. 时间同步管理器(TimeSyncMgr),访问接口 `FW.TimeSyncMgr`
     _**可以获取经过服务器校正的时间,有效防止玩家修改时间.需要在启动时调用一次同步**_[README.md](README.md)
> 11.  框架提供 泛型有限状态机类,可以在宿主类new一个状态机 `HMFW.Fsm<T>` ,并自行编写状态类 `HMFW.FsmState<T>`
> 12. 反内存修改作弊管理器(AntiCheatDataMgr),访问接口 `FW.AntiCheatDataMgr`,使用方式请参考AntiCheatDataMgr类的注释
### 框架扩展方法

_模块的扩展和增加新模块的方式请参考示例中的 **`Assets/HMFW/Samples/SampleURP/FWExtend.cs`** 类_

#### 框架所有模块分为2种:

> ##### 1.框架自带模块
> 我们可以 **彻底替换** ,或者在其上 **扩展函数**
>1. 彻底替换:在使用模块前,直接定义相应的类(需要继承基类) `FW.UIMgr = new UIMgrFairyGUI();`其中`UIMgrFairyGUI`
    继承于`UIMgr`
>2. 扩展接口:可以在模块上扩展一些需要的接口:

 ```csharp
public static class SampleUIMgrExtend
{
    //用这样的方式就通过 FW.UIMgr.UIMgrExtendMethod 访问了
    public static void UIMgrExtendMethod(this UIMgrBase uiMgrBase)
    {
        if (uiMgrBase.GetType() == typeof(UIMgr))
        {
            var uiMgr = uiMgrBase as UIMgr;
            //----扩展逻辑
        }
    }
}
```

> ##### 2.自定义模块
> 我们可以自由的添加项目需要的模块,并保持访问一致,这一功能对特色项目的特殊需求会非常有帮助
> 例如:我们想要扩展一个叫做Timer的模块,那么首先建立这个Timer类的主要逻辑,然后使用静态扩展即可,
> 访问的方式非常简单,通过`FW.CustomAPI.Timer()`即可访问

```csharp
public static class FWExtend
{
    public static Timer Timer(this FW fw)
    {
        return Timer.Instance;
    }
}
```

 ***

### 自定义纹理设置(纹理预设)

打开 **HMFW → 自定义纹理设置(纹理预设)**，可以按目录或文件名为新纹理指定导入预设。例如，UI 图标和背景图放在同一目录时，可以分别使用不同的压缩格式。[CustomTextureImport](Assets/HMFW/Editor/CustomTextureImport) 只处理使用 `TextureImporter` 的纹理。

1. 窗口和 Inspector 共用 `Assets/Editor/HMFW/CustomTextureImportConfig.asset`。配置表保存功能开关和各组规则。项目中没有配置表时，点击 **创建配置表**，新表默认关闭。
2. 点击 **+ 添加配置组**，选择一份从 `TextureImporter` 创建的预设。用 **路径列表** 的 `+` 和 `-` 增删条目，每行填写一条从 `Assets` 开始的路径。目录、文件和通配符可以混填。
3. 勾选 **启用自定义纹理设置**。工具只在首次导入未携带 `.meta` 的纹理时自动应用匹配的预设。修改配置、关闭功能或重新导入已有纹理都不会重新应用自定义预设。

预设的生效顺序为 **Unity 默认预设 → Spine 纹理预设（如适用）→ 自定义纹理设置**。后应用的预设只覆盖它包含的属性，排除的属性保留之前的设置。没有匹配规则时，工具保留 Unity 和 Spine 的处理结果。

| 路径示例 | 生效范围 |
| --- | --- |
| `Assets/UI` | 该目录及全部子目录。多个目录命中时，离纹理最近的目录优先。 |
| `Assets/UI/Gold.png` | 只匹配指定文件。 |
| `Assets/UI/Icon_*.png` | 只匹配 `Assets/UI` 这一层中以 `Icon_` 开头的 PNG 文件。点击 **定位** 可按文件名顺序找到第一张匹配的纹理。 |

匹配忽略大小写。通配符只能用于文件名，`*` 匹配零个或多个字符，`?` 匹配一个字符。文件规则优先于目录规则。例如，给 `Assets/UI` 配置预设 A，给 `Assets/UI/Icon_*.png` 配置预设 B，`Icon_Play.png` 使用 B，其他未命中文件规则的纹理使用 A。若再为 `Assets/UI/Icon_Play.png` 单独配置预设，两条文件规则会同时命中，工具会提示冲突并跳过该纹理。

启用功能并配置有效规则后，在窗口或 Inspector 点击 **检查纹理**。工具只核对预设包含的属性，跳过缺失文件并保留配置。窗口按预设列出不符的纹理，单独显示检查失败的原因。点击路径可在 Project 窗口定位纹理。检查不会修改纹理，结果仅保留在当前窗口中。

在 **待人工检查列表** 中，点击某行的 **设置**，可将该组预设应用到这一张纹理。点击组名右侧的 **统一设置**，确认预设名和数量后，只处理该组列出的纹理。工具会重新导入实际发生变化的纹理，并重新检查以更新列表和统计。检查失败或规则冲突的条目只能定位。

 ***

### 收集框架子类

新增、删除或重命名 UI 类、游戏状态类或 `FSM<T>` 状态类后，退出播放模式，打开 Unity 菜单 **HMFW → 收集框架子类**，点击 **保存并收集**。收集成功后，清单会生成在 `Assets/HMFWGenerated/Resources`。

需要随热更发布清单时，在 **同步复制目录** 填写项目内、`Resources` 以外的相对路径，例如 `Assets/Bundles/FrameworkClasses`。以后每次点击 **保存并收集**，都会自动把相同的 JSON 清单复制一份到该目录，供项目的资源工具打包。留空时只生成母包清单。

目录设置保存在 `ProjectSettings/HMFWClassCollector.asset`。将设置和生成的文件提交 Git，`Assets` 下对应的 `.meta` 也一并提交。更换或清空同步复制目录时，请检查旧目录中的副本，避免继续打包过期清单。

在 [FrameworkClassCollector.Modules.cs](Assets/HMFW/Editor/FrameworkClassCollector.Modules.cs) 的 `_modules` 中，每个模块只需填写基类和清单名。基类需要能从 `HM.HMFW.Editor` 程序集访问。清单名与运行时读取的名称一致，不含目录和扩展名。

编辑器收集当前 Player 程序集中的具体子类，跳过抽象类和未封闭的泛型。每份 JSON 都是字符串数组，例如 `["HMFW.Home, HM.HMFWFairyGUIExtension"]`。

| 生成到 `Assets/HMFWGenerated/Resources` 的文件 | 收集的基类 | 运行时处理 |
| --- | --- | --- |
| `HMFWUIClassData.json` | `UIBase` | `UIMgr` 读取 `UIAttribute`，按完整类名和别名注册 UI。 |
| `HMFWGameStateClassData.json` | `GameStateBase` | `GameFsmMgr` 按短类名查找游戏状态。具体游戏状态的短名必须唯一，即使位于不同命名空间或程序集。 |
| `HMFWFsmStateClassData.json` | `FsmState<>` | `FSM<T>` 按宿主类型和状态短类名查找状态。`ActorEntity` 和 `ArmyEntity` 可以各有一个 `IdleState`。同一宿主下的状态短名必须唯一，即使状态定义在不同的 DLL 中。 |

不同 UI 的完整类名和别名不能重名。手动收集时，编辑器会在写文件前报告冲突的名称、两个 UI 类型和各自的程序集，构建 Player 时也会检查。同一个 UI 可以把自己的完整类名用作别名。

只有在编辑模式下点击 **保存并收集** 才会生成清单和 `Assets/HMFWGenerated/link.xml`。进入 Play 或构建 Player（如 APK）前，HMFW 按当前构建目标扫描框架子类，核对母包清单和已配置的热更副本。清单缺失、格式错误或类名不一致时，Play 会在 Console 报错并继续运行，Player 构建会中止。请回到窗口点击 **保存并收集** 后重新构建。单独构建 AA 或其他热更资源时，HMFW 不校验或生成清单。采用 Unity 默认设置（开启 Domain Reload）时，每轮 Play 都会重新初始化类型缓存。

### 运行时查找与刷新

直接调用 `FW.UIMgr.OpenUI("Home")` 即可。默认 `UIMgr` 和 `UIMgrFairyGUI` 都会自动初始化。提前调用 `Init()`、访问 `UGUIRoot` 或获取分组只会准备 UI 环境。首次按名称打开、查询或关闭界面时，管理器自动读取类型清单。提前调用补充、扫描或刷新接口也能准备类型表，UI 根节点仍在首次使用时创建。

管理器跳过尚未加载的类型。已加载的 UI 如果缺少 `UIAttribute` 或别名为空，管理器会报错并跳过该条。运行时直接按完整类名和别名登记，查询时优先使用别名。每个已注册的 UI 类型只反射读取一次 `UIAttribute`，打开、关闭和排序时复用缓存。

热更增加了类时，在 DLL 加载完成后回到主线程。业务通过 AA 取得对应清单的 `TextAsset`，将 `text` 解析为字符串数组，然后交给相应的管理器。一份清单可以包含母包已有类型。`AddClassNames` 当场跳过已登记的类型，登记新类型。DLL 已加载时，一次调用后即可使用。

```csharp
FW.UIMgr.AddClassNames(uiNames);
FW.GameFsmMgr.AddClassNames(gameStateNames);
fsm.AddClassNames(fsmStateNames); // 只登记属于此宿主的状态
```

业务也可以单独调用 `FW.UIMgr.ScanAndAddClasses()`、`FW.GameFsmMgr.ScanAndAddClasses()` 或 `fsm.ScanAndAddClasses()`。每次调用只扫描当前已加载的程序集。启动和日常查询仍按需读取母包清单。

如果提前传入了清单，管理器会保留尚未解析的类名。DLL 就绪后，调用对应模块的 `ReloadClassData()` 或再次传入这份清单，即可补上新类型。首次刷新会准备默认清单，之后只处理已知类名中尚未登记的类型。已注册的 UI 继续使用原来的别名和特性，已打开的界面、等待队列和状态实例继续使用原对象。

继承 `UIMgr` 时，按需要重写以下方法。

- `Init()` 负责准备根节点和分组。自行创建环境后设置 `Inited = true`，无需调用 `LoadUIClassData()`。
- `UITypeDataInit()` 负责首次准备类型表。此时根节点可能尚未创建。继承的管理器可以调用 `base.UITypeDataInit()` 读取母包清单，也可以调用 `AddClassNames()` 提供自己的清单。后续刷新只重试待加载的类名。
- `RegisterUIType(Type)` 负责登记单个 UI。重写别名规则时，将成功注册的类型放入 `AllUIBaseTypes[type.FullName]`，后续追加或扫描即可直接跳过。FairyGUI 扩展沿用默认实现。
- 自行重写 `ReloadClassData()` 的管理器负责自己的去重和重试规则。使用继承的类型表时，首次初始化完成后设置 `UIClassDataLoaded = true`。

`GameFsmMgr` 和 `FSM<T>` 的泛型、`Type` 入口直接使用指定类型。按短类名查询时只解析同名候选，并缓存成功结果。目标程序集尚未加载时，本次查询失败，加载完成后可再次调用原接口。框架不会自动重放失败的请求。

从大厅切换到战斗时，两个状态机都会在调用大厅的 `LeaveState()` 前将 `CurrentState` 设为战斗，`LastState` 设为大厅。此时 `CheckCurrentState<BattleState>()` 已返回 `true`。业务需要等切换完成再执行时，使用 `!fsm.BeStateChanging && fsm.CheckCurrentState<BattleState>()`。切换期间框架暂停状态更新，`FSM<T>` 的行为接口也等切换完成后才可取得。

同一宿主类型的 `FSM<T>` 实例共享补充清单和类型缓存，各实例独立保存状态对象。`UIMgrBase` 和 `GameFsmMgrBase` 分别提供可重写的 `AddClassNames`、`ScanAndAddClasses` 和 `ReloadClassData`。直接继承这些基类并自行管理类型的业务管理器，需要按自己的注册规则实现相应接口。

- 旧扩展若重写了状态机的 `UITypeDataInit()`，请将 `GameFsmMgr` 中的重写移到 `ReloadClassData()`，将 `FSM<T>` 中的重写改为 `InitializeFsmClassData()`。调用基类方法时也要同步改名。
- `FSM<T>.GetStateInstance<T2>()` 的类型参数和返回值已修正为当前宿主的状态类型 `T2`，约束为 `T2 : FsmState<T>`。重写此方法的扩展需要同步修改。

### UI管理器(UIMgr)模块使用说明

UI管理器(UIMgr),访问接口 `FW.UIMgr`

_**框架ui已经支持对`FairyGUI`的扩展,请在安装完`FairyGUI SDK`后到`UnityPackageManager`中`HMFW`
包中安装示例:`FairyGUIExtention`**_

> * 优先级(priority)的定义
>1. 框架对所有管理的ui进行了优先级(priority)的设定,且按照priority每100进行分组,如(0-99)为一个ui组,(100-199)又是一个ui组
>2. 在打开ui时可传入priority(默认100),即可对ui的展示层级进行排序.

> * UI组(UIGroup)的作用
>1. 快速关闭全组ui或者组内部分ui.
>2. 对组内ui数量进行限制,当超过限制数量时,新打开的ui会等待打开,并在同组其他ui被关闭时自动打开
>3. 对组内已经显示的ui进行遮蔽操作,隐藏/遮蔽同组的其他ui
>4. 需要设置组限制,请调用`FW.UIMgr.GetGroupSetting(200).BusyLimit = 1 `,默认为0不限制

> * 打开/关闭类型(OpenType/UICloseType)的作用
>1. 代表打开ui时的方式,可以排队打开/立刻打开/覆盖打开等,具体请见枚举`UIOpenType`
>2.
代表关闭ui时的方式,在关闭一组或者全部ui的时候,可以选择不同的关闭方式,可以关闭全部/等待中的/显示中的,具体请见枚举`UICloseType`

> * 脚本定义
>* 脚本会自动附加到ui预制体的根节点上,预制体根节点可以是画布也可以不是画布
>1. 每个ui必须有一个继承于UIBase的类,其继承于MonoBehaviour,可以使用所有unity自带的生命周期,这就是ui的脚本
>2. 继承UIBase后,还必须实现特性`UGUIResAttribute`(使用UGUI时)其继承于`UIAttribute`,需要输入其预制体的加载地址(aa包)及别名
>3. 对于`UGUIResAttribute`特性中资源地址中某些需要运行时确定的字段,我们可以使用自定义的标签来代替,并在运行时设置其对应的值,ui系统在加载时会自动替代,例如多国语言的预制体在不同的目录下时,非常有用
>4. 例如 `FW.UIMgr.SetUrlReplace("[L]","English");`即可将`UGUIResAttribute`特性中资源地址中带有`[L]`
    的地方替换为`English`

> * 返回键队列管理器(BackBtnQueueMgr)自动支持
>* 重写UIBase的beBackBtnQueueUI为True即可将UI添加到返回键队列管理器(BackBtnQueueMgr),当返回键被触发,会按照顺序关闭设定的ui.此字段默认为false

### 对FairyGUI的支持

> 1. 针对项目需求,我们添加了对FairyGUI的管理支持,请先在项目中添加`FairyGUI SDK`后到`UnityPackageManager`中`HMFW`
     包中安装示例:`FairyGUIExtention`**_
>2. Fgui的所有启用/关闭/等待/覆盖功能都已如ugui使用.
>3. FGUI的脚本需要继承`FairyGUIBase`,其也继承`UIBase`,只是扩展了一个`MyGObject`字段,用来访问脚本所在的`GObject`(
    FairyGUI)对象
>4. Fgui的脚本需要实现`FGUIResUrlAttribute` 特性,其跟`UGUIResAttribute`一样,也是继承于`UIAttribute`,但需要填写的内容有所不同

### 对Unity Ecs的扩展支持

> 针对项目需求,我们添加了对Unity Ecs的扩展和支持,请先在项目的`UnityPackageManager`中添加`com.unity.entities.graphics`
> 后,再选择`HMFW`包中安装示例:`HMFWEcsExtension`**_
>1. `AutoDestroySystem` **自动销毁系统**  
    某些特效预制体需要计时销毁的话可以使用它,向一个`Entity`添加`AutoDestroyComponent`组件即可设定自动销毁`Entity`
    和其`子Entity`.
    另外预制体还可以添加`AutoDestroyAuthoring`脚本自动添加销毁组件
>2. `EcsGlobalEventSystem` **Ecs中的全局事件系统**  
    某些时候需要从ecs中发出全局事件,那么就可以使用本系统,会在下一帧统一调用HMFW的全局事件系统发送事件.便捷使用方式:
    EcsGlobalEventComponent实例.SendEvent()或者SentEventInJob(),因为是最终是调用ecb来发送,所以需要传入ecb使用
>3. `PrefabResSystem` **预制体资源系统**  和 `PrefabResAuthoring` **预制体烘焙组件**  
    项目或者子场景中预制体资源的管理,请采用预制体管理系统进行:  
    3.1 请先配置`PrefabsResConfigSO`的配置表,可通过菜单栏`Assets->Create->HMFW->Ecs->PrefabsResConfig`
    来创建,或者右键点击资源目录后选择`Create/HMFW/Ecs/PrefabsResConfig`创建.  
    3.2 将预制体拖入配置表,并赋值一个id.  
    3.3 在Ecs中即可根据这个id从 `SystemAPI.GetSingleton<PrefabResSingleton>().PrefabMap`
    组件中的HashMap中拿到这个预制体的Entity  
    3.4 在游戏场景的某个`SubScene` 添加一个空物体,然后向其添加`PrefabResAuthoring`
    脚本,并将刚刚配置好的`PrefabsResConfigSO`拖入其中
    注意:此预制体id是`World`唯一,如果2个不同的游戏场景资源id相同没有问题,否则请自行管理好此id
>4. `PrefabInstantiateSystem` **预制体实例化系统**  
    需要实例化某个预制体的时候,请创建一个 `Entity` 并向其添加 `PrefabInstantiateComponent`
    组件,设置好坐标,预制体id,即可在结束帧时创建新的预制体实例
>5. `EntityDestroyExtension` **销毁Entity的扩展方法**  
    扩展了两个将子entity一起销毁的方法
>6. `GameStateSceneTestWithSubScene` **测试场景的ecs专用脚本**  
    场景中有subScene的时候,如果定义了 `UNITY_DISABLE_AUTOMATIC_SYSTEM_BOOTSTRAP`
    编译符,不自动创建世界的话,会出现subScene不自动加载的情况,可以将场景中`GameStateSceneTest`
    脚本实例替换为`GameStateSceneTestWithSubScene`
