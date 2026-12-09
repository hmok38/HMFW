using System;
using HMFW.Tools;
using UnityEditor;
using UnityEngine;

namespace HMFW.Editor
{
    /// <summary>手动收集框架子类。填写同步复制目录后，每次收集都会将相同的清单复制到该目录。</summary>
    internal sealed class FrameworkClassCollectorWindow : EditorWindow
    {
        private string _folder;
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
            _folder = EditorGUILayout.TextField("同步复制目录", _folder);
            EditorGUILayout.HelpBox("留空时只生成母包清单。填写后，每次点击“保存并收集”，都会自动把相同的清单复制一份到该目录。\n" +
                "请填写项目内的相对路径，例如 Assets/Bundles/FrameworkClasses。请选择 Resources 以外的目录。", MessageType.Info);
            var settings = FrameworkClassCollectorSettings.instance;
            if (settings.HasHotFolder && _folder.Trim().Replace('\\', '/').TrimEnd('/') != settings.HotFolder)
                EditorGUILayout.HelpBox($"更换目录后，请检查旧目录 {settings.HotFolder} 中的清单，避免继续打包旧副本。", MessageType.Info);
            if (GUILayout.Button("保存并收集"))
            {
                try
                {
                    settings.SaveAndCollect(_folder);
                    _folder = settings.HotFolder;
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
