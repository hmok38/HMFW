# HMFW框架对FairyGUI的扩展包
### 本扩展包可以让HMFW框架支持和管理FairyGUI制作UI

导入示例后，打开 **HMFW/收集框架子类**，点击 **保存并收集**。将 `UIMgrFairyGUI` 赋给 `FW.UIMgr` 后即可按别名打开界面。首次按名称查询时，管理器会自动初始化并读取清单。

热更 DLL 加载完成后，调用 `FW.UIMgr.AddClassNames(uiNames)` 即可按别名打开新增的界面，也可以用 `FW.UIMgr.ScanAndAddClasses()` 扫描已加载的程序集。如果清单先到，等 DLL 就绪后调用 `FW.UIMgr.ReloadClassData()` 补登记。已注册的界面沿用原来的 `UIAttribute` 和别名。
