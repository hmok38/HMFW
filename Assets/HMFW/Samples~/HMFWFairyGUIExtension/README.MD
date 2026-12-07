# HMFW框架对FairyGUI的扩展包
### 本扩展包可以让HMFW框架支持和管理FairyGUI制作UI

导入示例后，在 Unity 编辑器中运行 **HMFW/收集框架子类**。将 `UIMgrFairyGUI` 赋给 `FW.UIMgr` 后即可按别名打开界面，无需手动调用 `Init()`。首次按名称查询 UI 时，管理器会自动读取清单。新增或删除其他示例中的 UI 后，再次运行同一菜单。
