using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Presets;
using UnityEngine;

namespace HM.HMFW.Editor
{
    /// <summary>编辑纹理导入配置，展示检查结果，允许用户按预设组或单张纹理应用设置。</summary>
    internal sealed class CustomTextureImportWindow : EditorWindow
    {
        private const string TITLE = "自定义纹理设置(纹理预设)";

        [NonSerialized] private CustomTextureImportConfigEditor _editor;
        [NonSerialized] private CustomTextureImportChecker _result;
        [NonSerialized] private readonly HashSet<Preset> _expandedPresets = new();
        [NonSerialized] private bool _scrollToResults;
        [NonSerialized] private Vector2 _scroll;
        [NonSerialized] private bool _showInstructions = true;
        [NonSerialized] private bool _showMismatches;
        [NonSerialized] private bool _showFailures;
        [NonSerialized] private bool _reload;
        [NonSerialized] private int _revision;

        private void OnEnable()
        {
            titleContent = new GUIContent(TITLE);
            _reload = true;
            CustomTextureImportPostprocessor.AssetsChanged += OnAssetsChanged;
        }

        private void OnDisable()
        {
            CustomTextureImportPostprocessor.AssetsChanged -= OnAssetsChanged;
            ClearResults();
            DestroyImmediate(_editor);
            _editor = null;
        }

        private void OnProjectChange()
        {
            // 配置表缺失或移出固定位置时才重新查找。其他项目变更只需刷新路径校验提示。
            _reload = _editor == null || _editor.target == null ||
                !CustomTextureImportConfig.IsConfigPath(AssetDatabase.GetAssetPath(_editor.target));
            Repaint();
        }

        private void OnInspectorUpdate()
        {
            // 只跟踪当前配置和引用预设的未保存修改，撤销其他对象的操作时保留检查结果。
            if (_editor == null || _editor.target == null)
            {
                return;
            }

            var revision = EditorUtility.GetDirtyCount(_editor.target);
            if (_revision != revision || _result != null && _result.HasChangedPresets())
            {
                _revision = revision;
                ClearResults();
                Repaint();
            }
        }

        private void OnGUI()
        {
            if (_reload)
            {
                SetConfig(CustomTextureImportConfig.Load());
            }

            using var view = new EditorGUILayout.ScrollViewScope(_scroll);
            _scroll = view.scrollPosition;
            DrawInstructions();
            if (_editor == null || _editor.target == null)
            {
                EditorGUILayout.HelpBox("当前项目尚未创建配置表。新配置默认关闭。", MessageType.Info);
                if (GUILayout.Button(new GUIContent("创建配置表", $"在 {CustomTextureImportConfig.ASSET_PATH} 创建默认关闭的配置表。")))
                {
                    try
                    {
                        SetConfig(CustomTextureImportConfig.Create());
                    }
                    catch (Exception exception) when (exception is not ExitGUIException)
                    {
                        Debug.LogException(exception);
                        EditorUtility.DisplayDialog("无法创建配置表", exception.Message, "确定");
                    }

                    Repaint();
                    GUIUtility.ExitGUI();
                }

                return;
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(true))
                {
                    EditorGUILayout.ObjectField(new GUIContent("配置表", CustomTextureImportConfig.ASSET_PATH),
                        _editor.target, typeof(CustomTextureImportConfig), false);
                }

                CustomTextureImportConfigEditor.DrawPingButton(CustomTextureImportConfig.ASSET_PATH);
            }

            _editor.OnInspectorGUI();
            if (_result != null && _revision == EditorUtility.GetDirtyCount(_editor.target))
            {
                DrawResults();
            }
        }

        [MenuItem("HMFW/" + TITLE)]
        private static void Open()
        {
            GetWindow<CustomTextureImportWindow>();
        }

        internal static void CheckTextures(CustomTextureImportConfig config)
        {
            // 两个入口都先清空上次结果。检查被取消或失败时，不再显示旧列表。
            var window = GetWindow<CustomTextureImportWindow>();
            window.SetConfig(config);
            window.RefreshResults(config);
            window._scrollToResults = window._result != null;
        }

        private void RefreshResults(CustomTextureImportConfig config)
        {
            try
            {
                // 绘制用的校验结果可能早于本次目录变更，检查时重新读取有效范围。
                _result = CustomTextureImportChecker.Check(config);
            }
            catch (Exception exception) when (exception is not ExitGUIException)
            {
                ClearResults();
                Debug.LogException(exception, config);
                EditorUtility.DisplayDialog("检查纹理失败", exception.Message, "确定");
            }

            Repaint();
        }

        private void SetConfig(CustomTextureImportConfig config)
        {
            ClearResults();
            _reload = false;
            _revision = config == null ? 0 : EditorUtility.GetDirtyCount(config);
            if (config == null || _editor == null || _editor.target != config)
            {
                DestroyImmediate(_editor);
                _editor = config == null
                    ? null
                    : (CustomTextureImportConfigEditor)UnityEditor.Editor.CreateEditor(config,
                        typeof(CustomTextureImportConfigEditor));
            }
        }

        private void OnAssetsChanged(string[] paths, bool movedOrDeleted)
        {
            // 只要有一条路径影响本次检查，整份统计和列表就需要重新生成。
            if (_result != null && Array.Exists(paths, path => _result.IsAffectedBy(path, movedOrDeleted)))
            {
                ClearResults();
                Repaint();
            }
        }

        private void ClearResults()
        {
            _result = null;
            _scrollToResults = false;
            _expandedPresets.Clear();
            _showMismatches = true;
            _showFailures = false;
        }

        private void DrawInstructions()
        {
            using var box = new EditorGUILayout.VerticalScope(EditorStyles.helpBox);
            _showInstructions = EditorGUILayout.Foldout(_showInstructions,
                new GUIContent("使用说明", "展开或收起功能用途、预设生效顺序、配置表和路径匹配说明。"), true);
            if (!_showInstructions)
            {
                return;
            }

            EditorGUILayout.LabelField("功能用途", EditorStyles.boldLabel);
            EditorGUILayout.LabelField(
                "按目录或文件名为纹理指定导入预设。例如，给 UI 目录设置一种压缩格式，再给其中的图标单独设置另一种。",
                EditorStyles.wordWrappedLabel);

            EditorGUILayout.LabelField("预设生效顺序", EditorStyles.boldLabel);
            EditorGUILayout.LabelField(
                "Unity 默认预设 → Spine 纹理预设（如适用）→ 自定义纹理设置\n" +
                "自定义预设只覆盖它包含的属性。排除的属性保留前面步骤的设置。",
                EditorStyles.wordWrappedLabel);

            EditorGUILayout.LabelField("配置表的作用", EditorStyles.boldLabel);
            EditorGUILayout.LabelField(
                "配置表保存开关和规则。每组选择一份 TextureImporter 预设，用列表的加减号增删路径。目录、文件和通配符可混填。\n" +
                "启用后，工具只在首次导入未携带 .meta 的纹理时自动应用预设。重新导入已有纹理时不会自动覆盖设置。\n" +
                "点击「检查纹理」只核对已有纹理的导入设置。工具会跳过缺失文件，保留配置，不计入统计。\n" +
                "在待人工检查列表中，点击「设置」只处理这一张纹理。点击「统一设置」并确认后，工具会对整组应用预设。\n" +
                "工具会重新导入有改动的纹理，并刷新检查结果。",
                EditorStyles.wordWrappedLabel);

            EditorGUILayout.LabelField("路径匹配规则", EditorStyles.boldLabel);
            EditorGUILayout.LabelField(
                "每行填写一条从 Assets 开始的路径。例如，Assets/UI 包含全部子目录，子目录有自己的规则时优先使用。\n" +
                "Assets/UI/Gold.png 和 Assets/UI/Icon_*.png 只匹配 UI 这一层，优先于目录规则。\n" +
                "匹配忽略大小写。通配符只能用于文件名，* 匹配零个或多个字符，? 匹配一个字符。\n" +
                "多条不同的文件规则命中同一张纹理时，工具会提示冲突并跳过该纹理。\n" +
                "点击通配符旁的「定位」，可按文件名顺序找到第一张匹配的纹理。",
                EditorStyles.wordWrappedLabel);
        }

        private void DrawResults()
        {
            EditorGUILayout.Space();
            var count = _result.MismatchCount;
            var failures = _result.Failures;
            EditorGUILayout.LabelField($"检查总数 {_result.Count}    符合配置 {_result.MatchedCount}    " +
                $"待人工检查 {count}    检查失败 {failures.Count}", EditorStyles.wordWrappedLabel);
            if (_scrollToResults && Event.current.type == EventType.Repaint)
            {
                _scrollToResults = false;
                _scroll.y = GUILayoutUtility.GetLastRect().y;
                Repaint();
            }

            // 检查失败时无法判断设置是否一致，单独展示路径和失败原因。
            if (failures.Count > 0)
            {
                _showFailures = EditorGUILayout.Foldout(_showFailures,
                    new GUIContent($"检查失败（{failures.Count}）", "展开查看未能完成检查的纹理及原因。"), true);
                if (_showFailures)
                {
                    foreach (var failure in failures)
                    {
                        DrawResultPath(failure.Key);
                        EditorGUILayout.HelpBox(failure.Value, MessageType.Error);
                    }
                }
            }

            if (count == 0)
            {
                return;
            }

            _showMismatches = EditorGUILayout.Foldout(_showMismatches,
                new GUIContent($"待人工检查列表（{count}）", "按目标预设分组，点击路径可定位纹理。"), true);
            if (!_showMismatches)
            {
                return;
            }

            foreach (var group in _result.Mismatches)
            {
                var preset = group.Key;
                if (preset == null)
                {
                    continue;
                }

                using var box = new EditorGUILayout.VerticalScope(EditorStyles.helpBox);
                using (new EditorGUILayout.HorizontalScope())
                {
                    string presetPath = AssetDatabase.GetAssetPath(preset);
                    var label = new GUIContent($"{preset.name}（{group.Value.Count}）",
                        $"展开查看不符合预设 {presetPath} 的纹理。");
                    bool expanded = EditorGUILayout.Foldout(_expandedPresets.Contains(preset), label, true);
                    var apply = new GUIContent("统一设置", "将本组预设应用到组内所有待检查的纹理。");
                    if (GUILayout.Button(apply, GUILayout.Width(76)) && EditorUtility.DisplayDialog("统一设置",
                        $"将预设「{preset.name}」应用到本组的 {group.Value.Count} 张纹理？\n{presetPath}\n\n" +
                        "只覆盖预设包含的导入属性，并重新导入有改动的纹理。", "应用", "取消"))
                    {
                        QueueApply(preset, group.Value);
                    }

                    if (!expanded)
                    {
                        _expandedPresets.Remove(preset);
                        continue;
                    }
                }

                _expandedPresets.Add(preset);
                foreach (var (path, guid) in group.Value)
                {
                    DrawResultPath(path, preset, guid);
                }
            }
        }

        private void DrawResultPath(string path, Preset preset = null, string guid = null)
        {
            using var row = new EditorGUILayout.HorizontalScope();
            if (GUILayout.Button(new GUIContent(path, $"在 Project 窗口定位 {path}"), EditorStyles.label,
                GUILayout.MinWidth(0), GUILayout.ExpandWidth(true)))
            {
                CustomTextureImportConfigEditor.Ping(path);
            }

            // 检查失败的行没有可用的目标预设，只提供定位。
            if (preset != null && GUILayout.Button(new GUIContent("设置", $"将预设「{preset.name}」应用到此纹理并重新导入。"),
                GUILayout.Width(44)))
            {
                QueueApply(preset, new[] { (path, guid) });
            }

            CustomTextureImportConfigEditor.DrawPingButton(path);
        }

        private void QueueApply(Preset preset, IReadOnlyList<(string Path, string Guid)> textures)
        {
            // 等当前列表绘制完再写入，防止重导入回调在遍历中清空检查结果。
            var result = _result;
            EditorApplication.delayCall += () =>
            {
                if (this == null || _result == null || _result != result)
                {
                    return;
                }

                var config = CustomTextureImportConfig.Load();
                if (config == null || !config.Enabled || _editor == null || _editor.target != config ||
                    _revision != EditorUtility.GetDirtyCount(config) || preset == null || result.HasChangedPresets())
                {
                    ClearResults();
                    Repaint();
                    EditorUtility.DisplayDialog("设置已取消", "配置表或预设已变化，请重新检查纹理。", "确定");
                    return;
                }

                // 先移除旧结果，保留展开的组和滚动位置。写入完成后以实际导入设置为准。
                _result = null;
                try
                {
                    int failures = CustomTextureImportPostprocessor.ApplyBatch(config, textures, preset);
                    if (failures > 0)
                    {
                        EditorUtility.DisplayDialog("设置纹理失败", $"{failures} 张纹理设置失败，请在控制台查看原因。", "确定");
                    }
                }
                catch (Exception exception) when (exception is not ExitGUIException)
                {
                    Debug.LogException(exception, config);
                    EditorUtility.DisplayDialog("设置纹理失败", exception.Message, "确定");
                }

                RefreshResults(config);
            };
        }
    }
}
