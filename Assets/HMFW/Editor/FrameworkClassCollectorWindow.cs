using System;
using HMFW.Tools;
using UnityEditor;
using UnityEditor.AddressableAssets.Settings;
using UnityEngine;

namespace HMFW.Editor
{
    /// <summary>设置项目的热更清单输出目录和 AA 分组，并生成清单。</summary>
    internal sealed class FrameworkClassCollectorWindow : EditorWindow
    {
        private string _folder;
        private AddressableAssetGroup _group;
        private string _message;
        private MessageType _messageType;

        [MenuItem(ClassDataUtility.Menu)]
        private static void Open()
        {
            GetWindow<FrameworkClassCollectorWindow>("收集框架子类");
        }

        private void OnEnable()
        {
            _folder = FrameworkClassCollectorSettings.instance.HotFolder;
            _group = FrameworkClassCollectorSettings.instance.Group;
        }

        private void OnGUI()
        {
            bool playing = EditorApplication.isPlayingOrWillChangePlaymode;
            if (playing)
            {
                EditorGUILayout.HelpBox(FrameworkClassCollector.EditModeRequiredMessage, MessageType.Info);
            }
            using var disabled = new EditorGUI.DisabledScope(playing);
            EditorGUILayout.LabelField("母包清单", "Assets/HMFWGenerated/Resources");
            _folder = EditorGUILayout.TextField("热更目录", _folder);
            _group = (AddressableAssetGroup)EditorGUILayout.ObjectField("热更分组", _group, typeof(AddressableAssetGroup), false);
            EditorGUILayout.HelpBox("热更目录使用项目相对路径，如 Assets/Bundles/FrameworkClasses。留空时仅生成母包清单。", MessageType.Info);
            var settings = FrameworkClassCollectorSettings.instance;
            if (settings.HasHotFolder && _folder.Trim().Replace('\\', '/').TrimEnd('/') != settings.HotFolder)
                EditorGUILayout.HelpBox($"更换目录后，请检查旧目录 {settings.HotFolder} 中的清单和 AA 条目，避免继续打包旧副本。", MessageType.Info);
            if (GUILayout.Button("保存并收集"))
            {
                try
                {
                    settings.SaveAndCollect(_folder, _group);
                    _folder = settings.HotFolder;
                    _group = settings.Group;
                    _message = "项目配置已保存，清单已生成。";
                    _messageType = MessageType.Info;
                }
                catch (Exception e)
                {
                    _message = e.Message;
                    _messageType = MessageType.Error;
                }
            }
            if (!string.IsNullOrEmpty(_message)) EditorGUILayout.HelpBox(_message, _messageType);
        }
    }
}
