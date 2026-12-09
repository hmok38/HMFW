using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Cysharp.Threading.Tasks;
using HMFW.Core;
using HMFW.Tools;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace HMFW
{
    /// <summary>按完整类名或别名查找 UI，管理界面实例和显示队列。</summary>
    public class UIMgr : UIMgrBase
    {
        protected const string UIGroupRootName = "UIGroup";
        /// <summary>根节点、摄像机和分组是否已初始化。</summary>
        protected bool Inited;
        /// <summary>当前管理器是否已处理过类型清单。热更程序集尚未加载时，注册结果可以为空。</summary>
        protected bool UIClassDataLoaded;

        // 两个缓存只保存已经成功解析的 UI，供扩展管理器复用。
        protected readonly Dictionary<string, Type> AllUIBaseTypes = new Dictionary<string, Type>();
        protected readonly Dictionary<string, Type> AllUIAliasTypes = new Dictionary<string, Type>();
        internal const string CLASS_DATA_FILE = "HMFWUIClassData";
        private readonly HashSet<string> _pendingUIClassNames = new HashSet<string>(StringComparer.Ordinal);
        private bool _loadingUIClassData;
        private bool _initializingUIClassData;
        private readonly Dictionary<Type, UIAttribute> _uiAttributes = new Dictionary<Type, UIAttribute>();

        /// <summary>
        /// 所有排队中,显示的,隐藏的UI,加载中的UI字典
        /// </summary>
        protected readonly Dictionary<string, List<UIInfo>> NameToUIMap = new Dictionary<string, List<UIInfo>>();

        /// <summary>
        /// 各组正在排队的UI
        /// </summary>
        protected readonly Dictionary<uint, List<UIInfo>> WaitingUIMap = new Dictionary<uint, List<UIInfo>>();

        /// <summary>
        /// 各组正在显示/隐藏/加载中  的ui
        /// </summary>
        protected readonly Dictionary<uint, List<UIInfo>> UIInGroupMap = new Dictionary<uint, List<UIInfo>>();

        /// <summary>
        /// UI根节点
        /// </summary>
        protected Transform MyUGUIRoot;

        public override Transform UGUIRoot
        {
            get
            {
                if (MyUGUIRoot == null)
                {
                    Init();
                }

                return MyUGUIRoot;
            }
        }

        protected Dictionary<uint, UIGroupSetting> UIGroupSettings;

        protected GameObject _uIGroupDemo;

        #region ----------Public Method----------------------------------

        protected void OnActiveSceneChanged(Scene arg0, Scene arg1)
        {
            for (int i = 0; i < Camera.allCameras.Length; i++)
            {
                var camera = Camera.allCameras[i];
                if (camera == _uguiMyUICamera) continue;
                var ad = camera.GetUniversalAdditionalCameraData();
                if (ad != null && ad.renderType == CameraRenderType.Base)
                {
                    ad.cameraStack.Add(_uguiMyUICamera);
                }
            }
        }

        /// <summary>初始化 UI 运行环境。首次使用时自动调用，不读取类型清单。</summary>
        public override void Init()
        {
            GameObject rootTeam = null;
            if (MyUGUIRoot == null)
            {
                var prefab = UnityEngine.Resources.Load<GameObject>(UGUIRootResourcesPath);
                rootTeam = UnityEngine.Object.Instantiate(prefab);
                UnityEngine.Object.DontDestroyOnLoad(rootTeam);

                _uguiMyUICamera = rootTeam.transform.Find("UICamera").GetComponent<Camera>();
                MyUGuiRootCanvasTr = rootTeam.transform.Find("RootCanvas");
                MyUGuiRootCanvas = MyUGuiRootCanvasTr.GetComponent<Canvas>();
                MyUGuiRootCanvas.renderMode = this.UguiRenderMode;
                if (MyUGuiRootCanvas.renderMode == RenderMode.ScreenSpaceCamera)
                {
                    SceneManager.activeSceneChanged += OnActiveSceneChanged;
                    _uguiMyUICamera.gameObject.SetActive(true);
                    MyUGuiRootCanvas.worldCamera = _uguiMyUICamera;
                    MyUGuiRootCanvas.sortingLayerID = this.UguiSortingLayer;
                    MyUGuiRootCanvas.sortingOrder = this.UguiOrderInLayer;
                }
                else
                {
                    _uguiMyUICamera.gameObject.SetActive(false);
                }

                var eventObj = Object.FindObjectOfType<UnityEngine.EventSystems.EventSystem>();
                if (eventObj == null)
                {
                    var input = new GameObject("EventSystem")
                        .AddComponent<UnityEngine.EventSystems.StandaloneInputModule>();
                    eventObj = input.gameObject.GetComponent<UnityEngine.EventSystems.EventSystem>();
                }

                UnityEngine.Object.DontDestroyOnLoad(eventObj.gameObject);
                MyUGUIRoot = rootTeam.transform;
                _uIGroupDemo = MyUGuiRootCanvasTr.Find("UIGroupDemo").gameObject;
                _uIGroupDemo.gameObject.SetActive(false); //关闭
            }

            UIGroupSettings = new Dictionary<uint, UIGroupSetting>
            {
                { 0, new UIGroupSetting() { GroupId = 0, GroupRoot = MyUGuiRootCanvasTr.Find($"{UIGroupRootName}0") } },
                {
                    100,
                    new UIGroupSetting() { GroupId = 100, GroupRoot = MyUGuiRootCanvasTr.Find($"{UIGroupRootName}100") }
                }
            };

            Inited = true;
        }


        public override UIGroupSetting GetGroupSetting(uint priorityBase)
        {
            if (!Inited)
            {
                Init();
            }

            var groupId = GetGroupId(priorityBase);
            if (this.UIGroupSettings.TryGetValue(groupId, out var groupSetting))
            {
                return groupSetting;
            }

            var setting = new UIGroupSetting() { GroupId = groupId, GroupRoot = CreatGroupRoot(groupId) };
            this.UIGroupSettings.Add(groupId, setting);
            return setting;
        }

        public override async UniTask<UIInfo> OpenUI(string uiNameOrAlias, uint priority = 100,
            UIOpenType uiOpenType = UIOpenType.Wait, params object[] args)
        {
            if (NeedDebugInfo)
            {
                Debug.Log($"OpenUI {uiNameOrAlias} @ {priority} with {uiOpenType} ");
            }

            var uiType = this.GetUIDataType(uiNameOrAlias);
            if (uiType == null) return default;

            var attribute = GetUIAttribute(uiType);
            if (attribute == null) return default;

            if (uiType.FullName != null && !attribute.BeMultiple &&
                NameToUIMap.TryGetValue(uiType.FullName, out List<UIInfo> uiInfos))
            {
                //不能多实例的,去查找,如果发现有相同的页面就直接返回即可
                if (uiInfos != null && uiInfos.Count > 0 &&
                    (!uiInfos[0].IsNull() || uiInfos[0].UIState == UIState.Loading))
                {
                    return uiInfos[0];
                }
            }

            var uiInfo = new UIInfo()
            {
                UIName = uiType.FullName,
                Priority = priority,
                UIState = UIState.Wait,
                Arg = args,
                UIOpenType = uiOpenType,
                UIType = uiType,
                UIAlias = attribute.UIAlias,
                UIShapeType = attribute.UIShapeType,
            };

            var rv = await OpenUIByUIInfo(uiInfo);
            ShowUIMapDebugInfo();
            return rv;
        }

        public override async UniTask<UIInfo> CloseUI(UIBase uiBase, params object[] args)
        {
            if (NeedDebugInfo)
            {
                Debug.Log($"CloseUI {uiBase.GetType().FullName} ");
            }

            if (!Inited)
            {
                Init();
            }

            var uiType = uiBase.GetType();

            if (NameToUIMap.TryGetValue(uiType.FullName, out var uiInfos))
            {
                if (uiInfos.Count <= 0) return default;
                var uiB = uiInfos.Find(x => x.UIBase == uiBase);

                if (uiB != null)
                {
                    var rv = await CloseUI(uiB.UIName, uiB.UIId, args);

                    ShowUIMapDebugInfo();
                    return rv;
                }
            }

            return default;
        }

        /// <summary>
        /// 关闭ui
        /// </summary>
        /// <param name="uiNameOrAlias">UI的类名或者别名</param>
        /// <param name="uiId">多实例的话请传入要关闭的id,传0会关闭第一个</param>
        /// <param name="args">要传入的参数</param>
        /// <returns></returns>
        public override async UniTask<UIInfo> CloseUI(string uiNameOrAlias, uint uiId = 0, params object[] args)
        {
            if (NeedDebugInfo)
            {
                Debug.Log($"CloseUI {uiNameOrAlias} uiId:{uiId}");
            }

            var uiType = this.GetUIDataType(uiNameOrAlias);
            if (uiType == null) return default;
            if (NameToUIMap.TryGetValue(uiType.FullName, out var uiInfos))
            {
                if (uiInfos.Count <= 0) return default;
                if (uiId != 0)
                {
                    var uiB = uiInfos.Find(x => x.UIId == uiId);

                    if (uiB != null)
                    {
                        var rv = await CloseUIByUISystem(uiB, args);
                        ShowUIMapDebugInfo();
                        return rv;
                    }
                }
                else
                {
                    //没有指定uiid的话,优先关闭正在显示的,
                    var uib = uiInfos.Find(x =>
                        x.UIState == UIState.Loading || x.UIState == UIState.Show || x.UIState == UIState.Hide);

                    if (uib == null)
                    {
                        uib = uiInfos[0];
                    }

                    uiInfos.Remove(uib);
                    var rv = await CloseUIByUISystem(uib, args);
                    ShowUIMapDebugInfo();
                    return rv;
                }
            }

            return default;
        }

        public override async UniTask CloseUIGroup(uint priorityBase, UICloseType uiCloseType = UICloseType.All)
        {
            if (NeedDebugInfo)
            {
                Debug.Log($"CloseUIGroup group:{priorityBase} with {uiCloseType}");
            }

            if (!Inited)
            {
                Init();
            }

            List<UIInfo> needDelUIInfos = new List<UIInfo>();
            var groupIn = GetGroupId(priorityBase);
            if (UIInGroupMap.TryGetValue(groupIn, out var showedUI))
            {
                if (uiCloseType is UICloseType.All or UICloseType.Showed)
                {
                    needDelUIInfos.AddRange(showedUI);
                }
            }

            if (WaitingUIMap.TryGetValue(groupIn, out var waitUI))
            {
                if (uiCloseType is UICloseType.All or UICloseType.Waiting)
                {
                    needDelUIInfos.AddRange(waitUI);
                }
            }

            var list = new List<UniTask>(needDelUIInfos.Count);
            for (int i = 0; i < needDelUIInfos.Count; i++)
            {
                var task = CloseUIByUISystem(needDelUIInfos[i], null);
                list.Add(task);
            }

            await UniTask.WhenAll(list);
            ShowUIMapDebugInfo();
        }

        public override async UniTask CloseAllUI(UICloseType uiCloseType = UICloseType.All, string[] excludedUIs = null)
        {
            if (NeedDebugInfo)
            {
                Debug.Log($"CloseAllUI excludedUIs:{excludedUIs?.Length ?? 0} with {uiCloseType}");
            }

            if (!Inited)
            {
                Init();
            }

            List<UIInfo> needDelUIInfos = new List<UIInfo>();
            string[] excludedUIType = new String[excludedUIs != null ? excludedUIs.Length : 0];
            if (excludedUIs != null && excludedUIs.Length > 0)
            {
                for (int i = 0; i < excludedUIs.Length; i++)
                {
                    Type uiType = GetUIDataType(excludedUIs[i]);
                    if (uiType != null)
                    {
                        excludedUIType[i] = uiType.FullName;
                    }
                }
            }


            foreach (var kv in NameToUIMap)
            {
                if (kv.Value == null || kv.Value.Count <= 0) continue;
                if (!excludedUIType.Contains(kv.Key))
                {
                    if (uiCloseType == UICloseType.All)
                    {
                        needDelUIInfos.AddRange(kv.Value);
                    }
                    else
                    {
                        for (int i = 0; i < kv.Value.Count; i++)
                        {
                            var info = kv.Value[i];
                            if (uiCloseType == UICloseType.Showed)
                            {
                                if (info.UIState is UIState.Show or UIState.Hide or UIState.Loading)
                                {
                                    needDelUIInfos.Add(info);
                                }
                            }
                            else if (uiCloseType == UICloseType.Waiting)
                            {
                                if (info.UIState is UIState.Wait)
                                {
                                    needDelUIInfos.Add(info);
                                }
                            }
                        }
                    }
                }
            }

            var list = new List<UniTask>(needDelUIInfos.Count);
            for (int i = 0; i < needDelUIInfos.Count; i++)
            {
                var task = CloseUIByUISystem(needDelUIInfos[i], null);
                list.Add(task);
            }

            await UniTask.WhenAll(list);
            ShowUIMapDebugInfo();
        }

        /// <summary>
        /// 获取UIInfo,如果不存在则代表未打开
        /// 注意:如果uiInfo存在也请检查其UIState状态
        /// 严重注意:禁止直接调用uiBase接口,需要调用请传事件
        /// </summary>
        /// <param name="uiNameOrAlias">要查找的ui的名字</param>
        /// <param name="uiId">可多实例的ui的Id,传默认0则代表这个ui不是多实例ui</param>
        /// <returns></returns>
        public override UIInfo GetUIInfo(string uiNameOrAlias, uint uiId = 0)
        {
            var uiType = this.GetUIDataType(uiNameOrAlias);
            if (uiType == null || string.IsNullOrEmpty(uiType.FullName)) return null;
            if (NameToUIMap.TryGetValue(uiType.FullName, out var uiInfos))
            {
                if (uiInfos.Count <= 0) return default; //没找到
                if (uiId == 0) //UIID永远不会是0,如果传0代表不是多实例的ui,那么就返回第一个就行
                {
                    return uiInfos[0];
                }

                //如果传了uiId那么就必须匹配uiId
                var uiB = uiInfos.Find(x => x.UIId == uiId);
                return uiB;
            }

            return null;
        }

        #endregion

        protected virtual async UniTask<UIInfo> OpenUIByUIInfo(UIInfo uiInfo, bool beCheckWait = false)
        {
            var attribute = GetUIAttribute(uiInfo.UIType);
            if (attribute == null) return default;

            //创建和获取组设置
            var groupSetting = GetGroupSetting(uiInfo.Priority);

            //获取组显示/隐藏/加载中的ui列表
            List<UIInfo> showedList = null;
            if (!UIInGroupMap.TryGetValue(groupSetting.GroupId, out showedList))
            {
                showedList = new List<UIInfo>();
                UIInGroupMap.Add(groupSetting.GroupId, showedList);
            }

            //获取组等待中的ui列表
            List<UIInfo> waitingList = null;
            if (!WaitingUIMap.TryGetValue(groupSetting.GroupId, out waitingList))
            {
                waitingList = new List<UIInfo>();
                WaitingUIMap.Add(groupSetting.GroupId, waitingList);
            }

            //检查是否需要等待
            var needWait = CheckNeedWait(showedList, uiInfo.UIOpenType, groupSetting, uiInfo.UIName);

            if (needWait)
            {
                if (beCheckWait)
                {
                    //因为是检查等待的操作,所以直接插入第一个继续等待
                    waitingList.Insert(0, uiInfo); //first就插入最前面
                }
                else
                {
                    if (uiInfo.UIOpenType == UIOpenType.Normal)
                    {
                        uiInfo.UIState = UIState.Error;
                        return uiInfo;
                    }

                    //需要等待就添加进来,然后等待有页面被关闭后再次打开
                    if (uiInfo.UIOpenType is UIOpenType.WaitFirst or UIOpenType.CoveredOrWait)
                    {
                        waitingList.Insert(0, uiInfo); //first就插入最前面
                    }
                    else
                    {
                        waitingList.Add(uiInfo);
                    }

                    if (!NameToUIMap.ContainsKey(uiInfo.UIName))
                    {
                        NameToUIMap.Add(uiInfo.UIName, new List<UIInfo>());
                    }

                    NameToUIMap[uiInfo.UIName].Add(uiInfo);
                }


                return uiInfo;
            }


            if (!NameToUIMap.TryGetValue(uiInfo.UIName, out var uiTypeUiInfos))
            {
                NameToUIMap.Add(uiInfo.UIName, new List<UIInfo>());
            }

            NameToUIMap[uiInfo.UIName].Add(uiInfo);
            DirtyAllUIInfoSorted = true;

            return await OpenHandleByUISystem(attribute, uiInfo, showedList, groupSetting);
        }

        protected virtual async UniTask<UIInfo> OpenHandleByUISystem(UIAttribute attribute, UIInfo uiInfo,
            List<UIInfo> showedList, UIGroupSetting groupSetting)
        {
            switch (attribute.UISystem)
            {
                case UISystem.UGUI:
                    await OpenHandleUGUI(attribute, uiInfo, showedList, groupSetting);
                    break;
            }

            return uiInfo;
        }

        protected virtual async UniTask<UIInfo> CheckWaitUI(UIGroupSetting groupSetting)
        {
            if (groupSetting == null) return default;


            if (WaitingUIMap.TryGetValue(groupSetting.GroupId, out var waitUIInfos) &&
                UIInGroupMap.TryGetValue(groupSetting.GroupId, out var groupUI))
            {
                if (waitUIInfos.Count > 0 && GroupCanShowNewUI(groupUI, groupSetting))
                {
                    //打开这个ui
                    var info = waitUIInfos[0];
                    waitUIInfos.RemoveAt(0);
                    return await OpenUIByUIInfo(info, true);
                }
            }

            return default;
        }

        protected virtual async UniTask<UIInfo> CloseUIByUISystem(UIInfo uiInfo, object[] args)
        {
            if (uiInfo == null)
            {
                Debug.LogError($"CloseUIHandle 中 uiInfo不能为空");
                return default;
            }

            var uiAttribute = GetUIAttribute(uiInfo.UIType);
            if (uiAttribute == null) return default;

            switch (uiAttribute.UISystem)
            {
                case UISystem.UGUI: return await CloseUIHandleUGUI(uiInfo, args);
            }

            return default;
        }

        protected virtual async UniTask<UIInfo> CloseUIHandleUGUI(UIInfo uiInfo, object[] args)
        {
            if (uiInfo == null) return default;
            if (uiInfo.UIState == UIState.Destroy) return uiInfo;
            var groupId = GetGroupId(uiInfo.Priority);
            if (uiInfo.UIState == UIState.Wait)
            {
                if (WaitingUIMap.TryGetValue(groupId, out var waitingUI))
                {
                    waitingUI.Remove(uiInfo);
                }
            }
            else
            {
                if (UIInGroupMap.TryGetValue(groupId, out var groupUI))
                {
                    groupUI.Remove(uiInfo);
                }
            }

            if (NameToUIMap.TryGetValue(uiInfo.UIName, out var list))
            {
                list.Remove(uiInfo);
            }

            uiInfo.UIState = UIState.Closing;
            if (uiInfo.UIBase != null)
            {
                await uiInfo.UIBase.OnUIClose(args);
                if (uiInfo.UIBase.beBackBtnQueueUI) FW.BackBtnQueueMgr.RemoveQueue(uiInfo.UIBase);
                Object.Destroy(uiInfo.UIBase.gameObject);
                uiInfo.UIState = UIState.Destroy;
                uiInfo.UIBase = null;
                DirtyAllUIInfoSorted = true;
                FW.GEventMgr.Trigger(UIMgr.UiCloseEventInternal, uiInfo.UIName, uiInfo.Priority);
            }

            if (uiInfo.UIOpenType is UIOpenType.CoveredNow or UIOpenType.CoveredOrWait)
            {
                //打开同组的其他ui显示
                if (UIInGroupMap.TryGetValue(groupId, out var groupUI))
                {
                    for (int i = 0; i < groupUI.Count; i++)
                    {
                        var uiTemp = groupUI[i];
                        if (uiTemp.UIState == UIState.Hide && uiTemp.UIBase != null)
                        {
                            uiTemp.UIState = UIState.Show;
                            uiTemp.UIBase.gameObject.SetActive(true);
                        }
                    }
                }
            }

            var setting = GetGroupSetting(uiInfo.Priority);
            await CheckWaitUI(setting);
            return uiInfo;
        }

        protected virtual Transform CreatGroupRoot(uint groupId)
        {
            int newIndex = MyUGuiRootCanvasTr.childCount;
            for (int i = 0; i < MyUGuiRootCanvasTr.childCount; i++)
            {
                var name = MyUGuiRootCanvasTr.GetChild(i).name;
                if (name.Equals("UIGroupDemo")) continue;
                if (uint.TryParse(name.Replace(UIGroupRootName, ""), out var childGroupId))
                {
                    if (groupId < childGroupId)
                    {
                        newIndex = i;
                        Debug.Log($"{groupId}组的index={newIndex}");
                        break;
                    }
                }
                else
                {
                    Debug.Log($"请移除 {MyUGuiRootCanvasTr.name} Ui根节点下的 {name} 物体,ui根节点下只能自动创建ui组节点");
                }
            }

            var tr = MyUGuiRootCanvasTr.Find($"{UIGroupRootName}{groupId}");
            if (tr == null)
            {
                tr = Object.Instantiate(_uIGroupDemo, MyUGuiRootCanvasTr).transform;
                tr.name = $"{UIGroupRootName}{groupId}";
                tr.SetSiblingIndex(newIndex);
                tr.gameObject.SetActive(true);
                tr.GetComponent<Canvas>().sortingOrder = (int)groupId;
            }

            return tr;
        }

        protected virtual async UniTask<UIInfo> OpenHandleUGUI(UIAttribute attribute, UIInfo uiInfo,
            List<UIInfo> showedList, UIGroupSetting groupSetting)
        {
            UGUIResAttribute uguiResAttribute = attribute as UGUIResAttribute;

            var preLoadUrlStrings = ReplaceUrl(uguiResAttribute.PreloadResUrl);
            uiInfo.UIState = UIState.Loading;
            showedList.Add(uiInfo);
            //开始加载就添加到显示列表中了
            if (preLoadUrlStrings != null && preLoadUrlStrings.Length > 0)
                await FW.AssetsMgr.LoadAssetsAsync<UnityEngine.Object>(preLoadUrlStrings.ToList());

            var uiPrefab = await FW.AssetsMgr.LoadAsync<GameObject>(ReplaceUrl(uguiResAttribute.UILoadUrl));

            //await结束后,检查一下uiInfo是否还存在,如果在这个过程总被关闭了,就不要实例化了.
            if (!showedList.Contains(uiInfo))
            {
                //没包含了,代表在加载的过程总被关闭了,那就不显示了吧
                if (uiInfo.UIState == UIState.Loading)
                {
                    uiInfo.UIState = UIState.Destroy;
                }

                return uiInfo;
            }


            var ui = UnityEngine.Object.Instantiate(uiPrefab, groupSetting.GroupRoot) as GameObject;
            var rectTransform = ui.transform as RectTransform;
            ResetRectTransform(rectTransform);

            var uiCom = ui.GetComponent(uiInfo.UIType) as UIBase;
            if (uiCom == null) uiCom = ui.AddComponent(uiInfo.UIType) as UIBase;
            uiInfo.UIBase = uiCom;
            uiCom.UiInfo = uiInfo;
            SortUI(showedList);

            if (uiInfo.UIState == UIState.Loading)
            {
                uiInfo.UIState = UIState.Show;
            }
            else if (uiInfo.UIState == UIState.Hide) //在加载的过程总,被其他ui强制hide了
            {
                uiCom.gameObject.SetActive(false); //关闭显示
            }

            //触发ui被打开前的事件
            FW.GEventMgr.Trigger(UIMgr.UiPreOpenEventInternal, uiInfo.UIName, uiInfo.Priority);
            if (uiCom != null) await uiCom.OnUIOpen(uiInfo.Arg);

            if (uiCom.beBackBtnQueueUI) FW.BackBtnQueueMgr.AddToQueue(uiCom);

            if (uiInfo.UIOpenType is UIOpenType.CoveredNow or UIOpenType.CoveredOrWait)
            {
                for (int i = 0; i < showedList.Count; i++)
                {
                    var tempUI = showedList[i];
                    if (tempUI != uiInfo &&
                        (tempUI.UIState is UIState.Show) &&
                        tempUI.UIBase != null)
                    {
                        tempUI.UIState = UIState.Hide;
                        tempUI.UIBase.gameObject.SetActive(false);
                    }
                    else if (tempUI != uiInfo && (tempUI.UIState is UIState.Loading))
                    {
                        tempUI.UIState = UIState.Hide;
                        if (tempUI.UIBase != null)
                        {
                            tempUI.UIBase.gameObject.SetActive(false);
                        }
                    }
                    else if (tempUI == uiInfo)
                    {
                        //不要对权限更高的内容进行处理
                        break;
                    }
                }
            }

            DirtyAllUIInfoSorted = true;
            FW.GEventMgr.Trigger(UIMgr.UiOpenedEventInternal, uiInfo.UIName, uiInfo.Priority);

            return uiInfo;
        }

        protected virtual Type GetUIDataType(string typeName)
        {
            if (!Inited)
            {
                Init();
            }
            LoadUIClassData();

            // 沿用别名优先的查找顺序。
            if (typeName != null && (AllUIAliasTypes.TryGetValue(typeName, out var type) ||
                                     AllUIBaseTypes.TryGetValue(typeName, out type)))
            {
                return type;
            }
            Debug.LogError($"未找到 UI“{typeName}”，请检查类名或别名。热更程序集加载后请调用 UIMgr.ReloadClassData()。");
            return null;
        }

        /// <summary>首次按名称查询时加载类型。业务已提前刷新时直接复用结果。</summary>
        protected void LoadUIClassData()
        {
            if (UIClassDataLoaded || _loadingUIClassData || _initializingUIClassData) return;
            // 首次查询仍调用业务重写的刷新方法。追加和扫描只准备类型表。
            _loadingUIClassData = true;
            try
            {
                ReloadClassData();
            }
            finally
            {
                _loadingUIClassData = false;
            }
        }

        /// <summary>首次读取 UI 清单，以后只重试未解析的类名。已有 UI 的别名和特性继续有效。</summary>
        public override void ReloadClassData()
        {
            if (!UIClassDataLoaded)
            {
                PrepareUIClassData();
                return;
            }
            foreach (var name in _pendingUIClassNames.ToArray()) AddUIClassName(name);
        }

        private void PrepareUIClassData()
        {
            if (UIClassDataLoaded || _initializingUIClassData) return;
            _initializingUIClassData = true;
            try
            {
                UITypeDataInit();
                UIClassDataLoaded = true;
            }
            finally
            {
                _initializingUIClassData = false;
            }
        }

        /// <summary>立即登记清单里的新 UI。尚未加载的类名留待下次重试，登记类型不创建 UI 根节点。</summary>
        public override void AddClassNames(IEnumerable<string> names)
        {
            PrepareUIClassData();
            foreach (var name in ClassDataUtility.NormalizeClassNames(names)) AddUIClassName(name);
        }

        /// <summary>扫描本次已加载的程序集，补充 UIBase 的具体子类。</summary>
        public override void ScanAndAddClasses()
        {
            PrepareUIClassData();
            foreach (var type in ClassDataUtility.ScanSubclasses(typeof(UIBase)))
                AddUIClassName(ClassDataUtility.GetTypeName(type), type);
        }

        /// <summary>首次使用类型表时登记默认清单。自定义管理器可通过 AddClassNames 提供自己的类名。</summary>
        protected virtual void UITypeDataInit()
        {
            foreach (var name in ClassDataUtility.LoadTypeNames(CLASS_DATA_FILE)) AddUIClassName(name);
        }

        private void AddUIClassName(string name, Type type = null)
        {
            var fullName = name.Substring(0, name.IndexOf(','));
            if (AllUIBaseTypes.TryGetValue(fullName, out var existing) && ClassDataUtility.GetTypeName(existing) == name)
            {
                _pendingUIClassNames.Remove(name);
                return;
            }
            type ??= ClassDataUtility.ResolveType(name);
            if (type == null)
            {
                _pendingUIClassNames.Add(name);
                return;
            }
            _pendingUIClassNames.Remove(name);
            RegisterUIType(type);
        }

        /// <summary>按完整类名和别名注册单个 UI。自定义管理器可重写此方法处理三种来源。</summary>
        protected virtual void RegisterUIType(Type type)
        {
            if (!type.IsSubclassOf(typeof(UIBase)))
            {
                Debug.LogError($"“{type}”没有继承 UIBase。");
                return;
            }
            if (AllUIBaseTypes.TryGetValue(type.FullName, out var registered) && registered == type) return;
            var attribute = GetUIAttribute(type);
            if (attribute == null) return;
            if (string.IsNullOrWhiteSpace(attribute.UIAlias))
            {
                Debug.LogError($"“{type}”的 UIAlias 为空。");
                return;
            }
            // 完整名和别名共用同一个查询入口，新名称不能遮住已注册的界面。
            if (AllUIBaseTypes.TryGetValue(type.FullName, out var existing) || AllUIAliasTypes.TryGetValue(type.FullName, out existing) ||
                AllUIAliasTypes.TryGetValue(attribute.UIAlias, out existing) || AllUIBaseTypes.TryGetValue(attribute.UIAlias, out existing))
            {
                Debug.LogError($"UI“{type.FullName}”（别名“{attribute.UIAlias}”）与 {ClassDataUtility.GetTypeName(existing)} 的注册名称冲突，跳过 {ClassDataUtility.GetTypeName(type)}。");
                return;
            }
            AllUIBaseTypes.Add(type.FullName, type);
            AllUIAliasTypes.Add(attribute.UIAlias, type);
        }

        /// <summary>同一类型注册后复用 UI 特性，扩展管理器也可通过此方法读取。</summary>
        protected UIAttribute GetUIAttribute(Type type)
        {
            if (_uiAttributes.TryGetValue(type, out var attribute))
            {
                return attribute;
            }

            // 通常在注册时读取。自定义管理器直接提供类型时，首次使用也能取得特性。
            try
            {
                attribute = (UIAttribute)Attribute.GetCustomAttribute(type, typeof(UIAttribute));
            }
            catch (Exception e)
            {
                Debug.LogError($"读取 {type.FullName} 的 UIAttribute 失败：{e.Message}");
                return null;
            }
            if (attribute == null)
            {
                Debug.LogError($"“{type.FullName}”缺少 UIAttribute。");
                return null;
            }
            _uiAttributes.Add(type, attribute);
            return attribute;
        }

        /// <summary>供自定义管理器显式清空 UI 类型表，并在下次使用时重新初始化。</summary>
        protected void ClearUIClassData()
        {
            UIClassDataLoaded = false;
            _pendingUIClassNames.Clear();
            _uiAttributes.Clear();
            AllUIBaseTypes.Clear();
            AllUIAliasTypes.Clear();
        }

        protected virtual void ResetRectTransform(RectTransform rectTransform)
        {
            rectTransform.anchorMax = new Vector2(1, 1);
            rectTransform.anchorMin = new Vector2(0, 0);
            rectTransform.pivot = new Vector2(0.5f, 0.5f);
            rectTransform.localScale = Vector3.one;
            rectTransform.anchoredPosition = new Vector2(0, 0);
            rectTransform.offsetMin = Vector2.zero;
            rectTransform.offsetMax = Vector2.zero;
        }

        protected virtual void SortUI(List<UIInfo> showUIInfos)
        {
            var showUIInfosCopy = showUIInfos.ToArray();

            Array.Sort(showUIInfosCopy, (x, y) => x.Priority.CompareTo(y.Priority));

            for (var i = 0; i < showUIInfosCopy.Length; i++)
            {
                var uiInfo = showUIInfosCopy[i];
                if (uiInfo.UIBase != null)
                {
                    uiInfo.UIBase.transform.SetSiblingIndex(i);
                }
            }
        }

        /// <summary>
        /// 获取优先级分组,即ui组的数值
        /// </summary>
        /// <param name="priority">优先级</param>
        /// <returns></returns>
        protected virtual uint GetGroupId(uint priority)
        {
            return priority / 100 * 100;
        }

        protected virtual bool CheckNeedWait(List<UIInfo> showedList, UIOpenType openType, UIGroupSetting setting,
            string uiName)
        {
            if (GroupCanShowNewUI(showedList, setting))
            {
                return false;
            }

            if (openType is UIOpenType.Now or UIOpenType.CoveredNow) return false;

            if (openType == UIOpenType.CoveredOrWait)
            {
                //这个是马上打开,但是如果有相同的页面被打开了,那么就需要等待
                var index = showedList.FindIndex(x => x.UIName == uiName);
                if (index < 0) return false;
            }

            return true;
        }

        protected virtual bool GroupCanShowNewUI(List<UIInfo> showedList, UIGroupSetting setting)
        {
            if (setting.BusyLimit <= 0) return true;
            if (showedList.Count < setting.BusyLimit) return true;
            return false;
        }

        protected virtual void ShowUIMapDebugInfo()
        {
            if (NeedDebugInfo)
            {
                StringBuilder allMapinfoB = new StringBuilder();
                allMapinfoB.Append("UI系统数据信息: NameToUIMap中数据:");
                foreach (var kv in NameToUIMap)
                {
                    if (kv.Value.Count > 0)
                    {
                        allMapinfoB.Append($"\n{kv.Value.Count} 个 {kv.Key}");
                    }
                }

                allMapinfoB.Append("\nUIInGroupMap 中数据:");
                foreach (var kv in UIInGroupMap)
                {
                    if (kv.Value.Count > 0)
                    {
                        allMapinfoB.Append($"\n {kv.Key} 组中显示的ui数量:{kv.Value.Count}");
                    }
                }

                allMapinfoB.Append("\nWaitingUIMap 中数据:");
                foreach (var kv in WaitingUIMap)
                {
                    if (kv.Value.Count > 0)
                    {
                        allMapinfoB.Append($"\n {kv.Key} 组中等待的ui数量:{kv.Value.Count}");
                    }
                }

                Debug.Log(allMapinfoB.ToString());
            }
        }

        /// <summary>
        /// 获取所有打开的UI信息--请勿手动添加和修改
        /// </summary>
        /// <returns></returns>
        public override Dictionary<string, List<UIInfo>> GetAllUIInfo()
        {
            return NameToUIMap;
        }

        /// <summary>
        /// 获取所有打开的UI信息,并且按照优先级排序--请勿手动添加和修改,包含所有状态的UI,优先级从低到高排序,同优先级的UI没有特定顺序
        /// </summary>
        /// <returns></returns>
        public override List<UIInfo> GetAllUIInfoSorted()
        {
            if (DirtyAllUIInfoSorted)
            {
                CalculateAllUIInfoSorted();
            }

            return AllUIInfoSorted;
        }

        protected virtual void CalculateAllUIInfoSorted()
        {
            AllUIInfoSorted.Clear();
            foreach (var kv in NameToUIMap)
            {
                if (kv.Value != null && kv.Value.Count > 0)
                {
                    AllUIInfoSorted.AddRange(kv.Value);
                }
            }

            AllUIInfoSorted.Sort((x, y) => x.Priority.CompareTo(y.Priority));
            DirtyAllUIInfoSorted = false;
        }

        protected bool DirtyAllUIInfoSorted = true;
        protected readonly List<UIInfo> AllUIInfoSorted = new List<UIInfo>();
    }

    /// <summary>
    /// UI管理器基类
    /// </summary>
    public abstract class UIMgrBase
    {
        /// <summary>
        /// ui即将被打开,在ui的onAwake之后onOpen之前被调用,监听此事件可获得ui被打开的回调,参数为 uiName(字符串) uiPriority(uint)
        /// </summary>
        public readonly string UiPreOpenEvent = "UiPreOpenEvent";

        /// <summary>
        /// ui已经被打开,在ui的onOpen之后被调用,监听此事件可获得ui被打开的回调,参数为 uiName(字符串) uiPriority(uint)
        /// </summary>
        public readonly string UiOpenedEvent = "UiOpenedEvent";

        /// <summary>
        /// ui被关闭,监听此事件可获得ui被打开的回调,参数为 uiName(字符串) uiPriority(uint)
        /// </summary>
        public readonly string UiCloseEvent = "UiCloseEvent";


        /// <summary>
        /// ui即将被打开,在ui的onAwake之后onOpen之前被调用,监听此事件可获得ui被打开的回调,参数为 uiName(字符串) uiPriority(uint)
        /// </summary>
        protected const string UiPreOpenEventInternal = "UiPreOpenEvent";

        /// <summary>
        /// ui已经被打开,在ui的onOpen之后被调用,监听此事件可获得ui被打开的回调,参数为 uiName(字符串) uiPriority(uint)
        /// </summary>
        protected const string UiOpenedEventInternal = "UiOpenedEvent";

        /// <summary>
        /// ui被关闭,监听此事件可获得ui被打开的回调,参数为 uiName(字符串) uiPriority(uint)
        /// </summary>
        protected const string UiCloseEventInternal = "UiCloseEvent";

        /// <summary>
        /// UGUIRoot的资源路径，必须是Resources目录下的资源，请参考框架Resources/FWPrefabs/UGUIRoot预制体
        /// </summary>
        public string UGUIRootResourcesPath = "FWPrefabs/UGUIRoot";

        /// <summary>
        /// 画布的渲染模式===仅Ugui有效,在第一次使用ui前设置才有效
        /// </summary>
        public RenderMode UguiRenderMode = RenderMode.ScreenSpaceCamera;

        /// <summary>
        /// 画布根节点的默认sortLayer--仅Ugui有效,在第一次使用ui前设置才有效
        /// </summary>
        public int UguiSortingLayer = 128;

        /// <summary>
        /// 画布的排序--仅Ugui有效,在第一次使用ui前设置才有效
        /// </summary>
        public int UguiOrderInLayer = 1000;

        /// <summary>
        /// 结构带的ui相机--仅Ugui有效
        /// </summary>
        protected Camera _uguiMyUICamera;

        /// <summary>
        /// ui摄像机--非ScreenSpaceCamera模式时请不要每帧频繁调用--仅Ugui有效
        /// </summary>
        public Camera UguiUICamera
        {
            get
            {
                if (this.UguiRenderMode == RenderMode.ScreenSpaceCamera) return this._uguiMyUICamera;
                return Camera.main;
            }
        }

        protected readonly Dictionary<string, string> UrlReplaceMap = new Dictionary<string, string>();

        /// <summary>
        /// 设置是否需要输出ui系统的信息
        /// </summary>
        public bool NeedDebugInfo = true;

        /// <summary>
        /// Ugui的根节点
        /// </summary>
        public abstract Transform UGUIRoot { get; }

        /// <summary>
        /// 初始化 UI 运行环境。默认管理器会在首次使用时自动调用，也可以提前调用以准备根节点。
        /// </summary>
        public abstract void Init();

        /// <summary>在主线程重载当前管理器的 UI 类型清单。不使用清单的管理器无需处理。</summary>
        public virtual void ReloadClassData()
        {
        }

        /// <summary>在主线程补充程序集限定的 UI 类名。自定义管理器可按自己的注册方式处理。</summary>
        public virtual void AddClassNames(IEnumerable<string> names) { }

        /// <summary>在主线程扫描已加载的程序集，补充当前管理器支持的 UI 类型。</summary>
        public virtual void ScanAndAddClasses() { }

        /// <summary>
        /// 获取某个ui组的设置文件，如果不存在则创建并保存
        /// </summary>
        /// <param name="priorityBase"></param>
        /// <returns></returns>
        public abstract UIGroupSetting GetGroupSetting(uint priorityBase);

        /// <summary>
        /// 开启ui
        /// </summary>
        /// <param name="uiNameOrAlias">ui的类fullName或者别名</param>
        /// <param name="priority">优先级,每100优先级为一个ui组,组内按照优先级确定显示顺序,组序号是0,100,200,序号越大越上层</param>
        /// <param name="uiOpenType">打开ui的方式,可以普通打开,等待打开,立刻打开,还有覆盖打开等</param>
        /// <param name="args">需要传入ui脚本中 onUiOpen函数的参数</param>
        /// <returns>返回ui的信息,但不要通过uibase进行任何操作</returns>
        public abstract UniTask<UIInfo> OpenUI(string uiNameOrAlias, uint priority = 100,
            UIOpenType uiOpenType = UIOpenType.Wait, params object[] args);

        /// <summary>
        /// 关闭ui,通过脚本关闭ui,一般在脚本内CloseUi(this)
        /// </summary>
        /// <param name="uiBase"></param>
        /// <param name="args"></param>
        /// <returns></returns>
        public abstract UniTask<UIInfo> CloseUI(UIBase uiBase, params object[] args);

        /// <summary>
        /// 关闭ui
        /// </summary>
        /// <param name="uiNameOrAlias">UI的类名或者别名</param>
        /// <param name="uiId">多实例的话请传入要关闭的id,传0会关闭第一个</param>
        /// <param name="args">要传入的参数</param>
        /// <returns></returns>
        public abstract UniTask<UIInfo> CloseUI(string uiNameOrAlias, uint uiId = 0, params object[] args);

        /// <summary>
        /// 根据传入的uiCloseType,关闭某一个ui组的ui
        /// </summary>
        /// <param name="priorityBase"></param>
        /// <param name="uiCloseType"></param>
        public abstract UniTask CloseUIGroup(uint priorityBase, UICloseType uiCloseType = UICloseType.All);

        /// <summary>
        /// 根据传入的uiCloseType 关闭所有的ui,除了excludedUIs包含的ui
        /// </summary>
        /// <param name="uiCloseType">关闭方法</param>
        /// <param name="excludedUIs">不关闭的ui,也可以传null</param>
        /// <returns></returns>
        public abstract UniTask CloseAllUI(UICloseType uiCloseType = UICloseType.All, string[] excludedUIs = null);

        /// <summary>
        /// 设置在加载预制体体或者资源时,需要自动替换的标签和标签内容(如:UGUIAttribute的UILoadUrl),如[L]代表语言目录
        /// 可以根据设定自动加载相应语言目录下的预制体,
        /// </summary>
        /// <param name="stringFlag">需要替换的标签,即ui脚本上设置的UIAttribute中的资源加载目录,尽量使用不会使用的标志如[L]</param>
        /// <param name="replaceStr">需要替换的内容</param>
        public virtual void SetUrlReplace(string stringFlag, string replaceStr)
        {
            if (!UrlReplaceMap.ContainsKey(stringFlag))
            {
                UrlReplaceMap.Add(stringFlag, replaceStr);
            }
            else
            {
                UrlReplaceMap[stringFlag] = replaceStr;
            }
        }

        protected virtual string ReplaceUrl(string inStr)
        {
            var rv = inStr;
            foreach (var kv in UrlReplaceMap)
            {
                rv = rv.Replace(kv.Key, kv.Value);
            }

            return rv;
        }

        protected virtual string[] ReplaceUrl(string[] inStr)
        {
            if (inStr == null || inStr.Length <= 0) return inStr;
            var rv = new string[inStr.Length];
            for (var i = 0; i < rv.Length; i++)
            {
                rv[i] = ReplaceUrl(inStr[i]);
            }

            return rv;
        }

        /// <summary>
        /// 获取UIInfo,如果不存在则代表未打开
        /// 注意:如果uiInfo存在也请检查其UIState状态
        /// 严重注意:禁止直接调用uiBase接口,需要调用请传事件
        /// </summary>
        /// <param name="uiNameOrAlias">要查找的ui的名字</param>
        /// <param name="uiId">可多实例的ui的Id,传默认0则代表这个ui不是多实例ui</param>
        /// <returns></returns>
        public abstract UIInfo GetUIInfo(string uiNameOrAlias, uint uiId = 0);

        /// <summary>
        /// UGUI的根画布Transform(fgui下为空)
        /// </summary>
        public virtual Transform MyUGuiRootCanvasTr { get; protected set; }

        /// <summary>
        /// UGUI的根画布(fgui下为空)
        /// </summary>
        public virtual Canvas MyUGuiRootCanvas { get; protected set; }

        /// <summary>
        /// 获取所有打开的UI信息--请勿手动添加和修改
        /// </summary>
        /// <returns></returns>
        public abstract Dictionary<string, List<UIInfo>> GetAllUIInfo();

        /// <summary>
        /// 获取所有打开的UI信息,并且按照优先级排序--请勿手动添加和修改,包含所有状态的UI,优先级从低到高排序,同优先级的UI没有特定顺序
        /// </summary>
        /// <returns></returns>
        public abstract List<UIInfo> GetAllUIInfoSorted();
    }
}
