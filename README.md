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

### 收集框架子类

首次使用或从旧版清单升级时，在 Unity 中执行 **HMFW/收集框架子类**。新增、删除、改名或移动类型到其他程序集，以及切换到包含不同程序集的构建目标后，都要重新收集。仅修改 UI 别名时无需重新收集。

在 [FrameworkClassCollector.Modules.cs](Assets/HMFW/Editor/FrameworkClassCollector.Modules.cs) 的 `_modules` 中，每个模块只需填写基类和清单名。基类需要能从 `HM.HMFW.Editor` 程序集访问。清单名与运行时读取的名称一致，不含目录和扩展名。

编辑器收集当前 Player 程序集中的具体子类，跳过抽象类和未封闭的泛型。每份 JSON 都是字符串数组，例如 `["HMFW.Home, HM.HMFWFairyGUIExtension"]`。

| 生成到 `Assets/HMFWGenerated/Resources` 的文件 | 收集的基类 | 运行时处理 |
| --- | --- | --- |
| `HMFWUIClassData.json` | `UIBase` | `UIMgr` 读取 `UIAttribute`，按完整类名和别名注册 UI。 |
| `HMFWGameStateClassData.json` | `GameStateBase` | `GameFsmMgr` 按短类名查找游戏状态。 |
| `HMFWFsmStateClassData.json` | `FsmState<>` | `FSM<T>` 从同名状态中选择继承 `FsmState<T>` 的类型。不同宿主可使用相同短类名。 |

进入 Play 时，编辑器校对清单格式和类型名称，发现差异会在 Console 提示。构建 Player 前会校对磁盘上的清单，缺少文件、格式错误或类型名称不一致时会停止构建。UI 特性、别名和状态宿主由运行时管理器检查。

收集菜单也会生成 `Assets/HMFWGenerated/link.xml`，供 Unity 构建时保留按名称加载的类型。将 `Assets/HMFWGenerated` 连同 Unity 生成的 `.meta` 文件纳入项目版本管理。

### 运行时查找与刷新

直接调用 `FW.UIMgr.OpenUI("Home")` 即可。默认 `UIMgr` 和 `UIMgrFairyGUI` 都会自动初始化。提前调用 `Init()`、访问 `UGUIRoot` 或获取分组只会准备 UI 环境。首次按名称打开、查询或关闭界面时，管理器才读取类型清单。

管理器跳过尚未加载的类型。已加载的 UI 如果缺少 `UIAttribute`、别名为空、完整类名或别名重复，管理器会报错并跳过该条，继续注册其余 UI。每个已注册的 UI 类型只反射读取一次 `UIAttribute`，打开、关闭和排序时复用缓存。

如果在热更程序集加载前已经读取过 UI 清单，加载完成后在主线程调用 `FW.UIMgr.ReloadClassData()`，再打开热更界面。若此前只初始化了 UI 环境，首次查询会自动读取清单。也可以提前刷新类型，刷新不会创建根节点，首次打开界面时会复用已注册的类型。

继承 `UIMgr` 时，按需要重写以下方法。

- `Init()` 负责准备根节点和分组。自行创建环境后设置 `Inited = true`，无需调用 `LoadUIClassData()`。
- `UITypeDataInit()` 负责注册类型和别名。首次加载和显式刷新都会调用它，框架负责清理缓存和设置 `UIClassDataLoaded`。此时根节点可能尚未创建。要保留默认注册逻辑，可调用 `base.UITypeDataInit()`。
- 完全重写 `ReloadClassData()` 且不调用基类实现时，由扩展自行管理缓存与编辑器失效处理。可用 `ClearUIClassData()` 清理继承的缓存，注册完成后设置 `UIClassDataLoaded = true`，即使当前没有可用类型也无需重复加载。

`GameFsmMgr` 和 `FSM<T>` 的泛型、`Type` 入口直接使用指定类型。按短类名查询时只解析同名候选，并缓存成功结果。目标程序集尚未加载时，本次查询失败，加载完成后可再次调用原接口。框架不会自动重放失败的请求。

需要重读状态清单时，分别调用 `FW.GameFsmMgr.ReloadClassData()` 或 `fsm.ReloadClassData()`。同一宿主类型的 `FSM<T>` 实例共享状态类型缓存。重载保留已创建的状态实例、当前状态、已打开的界面和等待队列。重载只读取现有清单，无法发现清单中没有的新类型。

`UIMgrBase` 和 `GameFsmMgrBase` 分别提供可重写的 `ReloadClassData()`。使用自定义管理器时先将实例赋给对应的 `FW` 属性。不使用清单的管理器可以沿用空实现。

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
