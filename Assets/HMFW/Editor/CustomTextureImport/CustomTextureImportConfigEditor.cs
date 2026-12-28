using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Presets;
using UnityEngine;
using SearchUtils = UnityEditor.Search.SearchUtils;

namespace HM.HMFW.Editor
{
    /// <summary>在 Inspector 和纹理设置窗口中编辑同一份导入配置，并通知窗口执行手动检查。</summary>
    [CustomEditor(typeof(CustomTextureImportConfig))]
    internal sealed class CustomTextureImportConfigEditor : UnityEditor.Editor
    {
        private const float PING_WIDTH = 44f;

        [NonSerialized] private List<string> _errors;
        [NonSerialized] private bool _hasValidRules;
        [NonSerialized] private int _revision;

        private void OnEnable()
        {
            EditorApplication.projectChanged += ResetValidation;
        }

        private void OnDisable()
        {
            EditorApplication.projectChanged -= ResetValidation;
        }

        /// <summary>先提交序列化属性，再校验目录和文件路径，决定能否检查。</summary>
        public override void OnInspectorGUI()
        {
            var config = (CustomTextureImportConfig)target;
            if (!CustomTextureImportConfig.IsConfigPath(AssetDatabase.GetAssetPath(config)))
            {
                EditorGUILayout.HelpBox($"工具只读取 {CustomTextureImportConfig.ASSET_PATH}。", MessageType.Warning);
                return;
            }

            serializedObject.Update();
            EditorGUILayout.PropertyField(serializedObject.FindProperty("_enabled"),
                new GUIContent("启用自定义纹理设置", "启用后自动处理首次导入且未携带 .meta 的纹理，并允许手动检查已有纹理。"));
            EditorGUILayout.HelpBox("路径从 Assets 开始。文件规则优先于目录规则，子目录优先于父目录。\n" +
                "修改配置或手动检查都不会改变已有纹理的导入设置。", MessageType.Info);
            var listChanged = DrawGroups(serializedObject.FindProperty("_groups"));

            serializedObject.ApplyModifiedProperties();

            // 增删配置组后，旧布局中的控件数量不再适用。先提交上面的修改，再开始新一轮布局。
            if (listChanged)
            {
                GUIUtility.ExitGUI();
            }

            // 配置本身的编辑、撤销和重做都按修改次数判断。项目目录变动则由 ResetValidation 使校验失效。
            var revision = EditorUtility.GetDirtyCount(config);
            if (_errors == null || _revision != revision)
            {
                _errors = new List<string>();
                _hasValidRules = config.HasValidRules(_errors);
                _revision = revision;
            }

            foreach (var error in _errors)
            {
                EditorGUILayout.HelpBox(error, MessageType.Error);
            }

            EditorGUILayout.Space();
            using var disabled = new EditorGUI.DisabledScope(!config.Enabled || !_hasValidRules);
            if (GUILayout.Button(new GUIContent("检查纹理", "对照预设检查已有纹理的导入设置，跳过缺失文件。")))
            {
                CustomTextureImportWindow.CheckTextures(config);
                GUIUtility.ExitGUI();
            }
        }

        private void ResetValidation()
        {
            _errors = null;
            Repaint();
        }

        private static bool DrawGroups(SerializedProperty groups)
        {
            for (var index = 0; index < groups.arraySize; index++)
            {
                var group = groups.GetArrayElementAtIndex(index);
                using var box = new EditorGUILayout.VerticalScope(EditorStyles.helpBox);
                using (new EditorGUILayout.HorizontalScope())
                {
                    group.isExpanded = EditorGUILayout.Foldout(group.isExpanded,
                        new GUIContent($"配置组 {index}", "展开或收起预设和路径列表。"), true);
                    if (GUILayout.Button(new GUIContent("删除组", "移除此组配置，保留纹理和预设。"), GUILayout.Width(60)))
                    {
                        groups.DeleteArrayElementAtIndex(index);
                        return true;
                    }
                }

                if (group.isExpanded)
                {
                    DrawPreset(group.FindPropertyRelative("_preset"));
                    EditorGUILayout.PropertyField(group.FindPropertyRelative("_paths"),
                        new GUIContent("路径列表", "使用列表的加减号增删路径，每行填写一条从 Assets 开始的路径。"), true);
                }
            }

            if (GUILayout.Button(new GUIContent("+ 添加配置组", "为一份纹理导入预设指定目录或文件路径。")))
            {
                // Unity 扩大数组时可能复制最后一项，新增组必须从空配置开始。
                groups.arraySize++;
                var group = groups.GetArrayElementAtIndex(groups.arraySize - 1);
                group.isExpanded = true;
                group.FindPropertyRelative("_preset").objectReferenceValue = null;
                var paths = group.FindPropertyRelative("_paths");
                paths.ClearArray();
                paths.isExpanded = true;

                return true;
            }

            return false;
        }

        private static void DrawPreset(SerializedProperty property)
        {
            EditorGUI.BeginChangeCheck();
            var preset = (Preset)EditorGUILayout.ObjectField(new GUIContent("预设", "仅支持 TextureImporter 的预设。"),
                property.objectReferenceValue, typeof(Preset), false);
            if (!EditorGUI.EndChangeCheck())
            {
                return;
            }

            if (preset != null && !CustomTextureImportConfig.IsTexturePreset(preset))
            {
                EditorUtility.DisplayDialog("预设类型不符", "请选择 TextureImporter 的纹理导入预设。", "确定");
                return;
            }

            property.objectReferenceValue = preset;
        }

        internal static void DrawPingButton(string path, Rect? position = null)
        {
            var rect = position ?? EditorGUILayout.GetControlRect(false, EditorGUIUtility.singleLineHeight,
                GUILayout.Width(PING_WIDTH));
            using var disabled = new EditorGUI.DisabledScope(string.IsNullOrEmpty(path));
            string hint = CustomTextureImportConfig.HasWildcards(path)
                ? "按文件名排序，定位第一张匹配的纹理。"
                : $"在 Project 窗口定位 {path}";
            if (GUI.Button(rect, new GUIContent("定位", hint)))
            {
                Ping(path);
            }
        }

        internal static void Ping(string path)
        {
            // 只在点击时查找第一张匹配的纹理，避免窗口每次重绘都扫描目录。
            if (CustomTextureImportConfig.HasWildcards(path))
            {
                string first = CustomTextureImportChecker.FindFirstTexture(path);
                if (string.IsNullOrEmpty(first))
                {
                    EditorUtility.DisplayDialog("定位纹理", $"没有找到匹配的纹理。\n{path}", "确定");
                    return;
                }

                path = first;
            }

            var id = SearchUtils.GetMainAssetInstanceID(path);
            if (id != 0)
            {
                EditorGUIUtility.PingObject(id);
            }
        }

        /// <summary>只在路径输入框旁保留定位按钮，由 Unity 绘制列表本身。</summary>
        [CustomPropertyDrawer(typeof(CustomTextureImportConfig.TexturePathAttribute))]
        private sealed class TexturePathDrawer : PropertyDrawer
        {
            /// <summary>为当前路径分配输入框和定位按钮的空间。</summary>
            public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
            {
                using var scope = new EditorGUI.PropertyScope(position, label, property);
                var button = new Rect(position.xMax - PING_WIDTH, position.y, PING_WIDTH, position.height);
                position.xMax = button.x - EditorGUIUtility.standardVerticalSpacing;
                var hint = new GUIContent("", "例如 Assets/UI、Assets/UI/Gold.png 或 Assets/UI/Icon_*.png。");
                EditorGUI.BeginChangeCheck();
                string value = EditorGUI.TextField(position, hint, property.stringValue);
                if (EditorGUI.EndChangeCheck())
                {
                    property.stringValue = value;
                }

                DrawPingButton(CustomTextureImportConfig.NormalizePath(property.stringValue), button);
            }
        }
    }
}
