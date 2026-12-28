using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Presets;
using UnityEngine;

namespace HM.HMFW.Editor
{
    /// <summary>显示配置表的编辑器，并在当前窗口内保存和展示最近一次手动检查的结果。</summary>
    internal sealed class ArtResourceConfigWindow : EditorWindow
    {
        private const string TITLE = "自定义纹理设置(纹理预设)";

        [NonSerialized] private ArtResourceConfigEditor _editor;
        [NonSerialized] private ArtResourceChecker _result;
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
            ArtResourcePostprocessor.AssetsChanged += OnAssetsChanged;
        }

        private void OnDisable()
        {
            ArtResourcePostprocessor.AssetsChanged -= OnAssetsChanged;
            ClearResults();
            DestroyImmediate(_editor);
            _editor = null;
        }

        private void OnProjectChange()
        {
            // 配置表缺失或移出固定位置时才重新查找。其他项目变更只需刷新路径校验提示。
            _reload = _editor == null || _editor.target == null ||
                !ArtResourceConfig.IsConfigPath(AssetDatabase.GetAssetPath(_editor.target));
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
                SetConfig(ArtResourceConfig.Load());
            }

            using var view = new EditorGUILayout.ScrollViewScope(_scroll);
            _scroll = view.scrollPosition;
            DrawInstructions();
            if (_editor == null || _editor.target == null)
            {
                EditorGUILayout.HelpBox("当前项目尚未创建配置表。新配置默认关闭。", MessageType.Info);
                if (GUILayout.Button(new GUIContent("创建配置表", $"在 {ArtResourceConfig.ASSET_PATH} 创建默认关闭的配置表。")))
                {
                    try
                    {
                        SetConfig(ArtResourceConfig.Create());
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
                    EditorGUILayout.ObjectField(new GUIContent("配置表", ArtResourceConfig.ASSET_PATH),
                        _editor.target, typeof(ArtResourceConfig), false);
                }

                ArtResourceConfigEditor.DrawPingButton(ArtResourceConfig.ASSET_PATH);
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
            GetWindow<ArtResourceConfigWindow>();
        }

        internal static void CheckResources(ArtResourceConfig config)
        {
            // 两个入口都先清空上次结果。检查被取消或失败时，不再显示旧列表。
            var window = GetWindow<ArtResourceConfigWindow>();
            window.SetConfig(config);
            try
            {
                // 绘制用的校验结果可能早于本次目录变更，检查时重新读取有效范围。
                window._result = ArtResourceChecker.Check(config);
                window._scrollToResults = window._result != null;
            }
            catch (Exception exception) when (exception is not ExitGUIException)
            {
                window.ClearResults();
                Debug.LogException(exception, config);
                EditorUtility.DisplayDialog("检查资源失败", exception.Message, "确定");
            }

            window.Repaint();
        }

        private void SetConfig(ArtResourceConfig config)
        {
            ClearResults();
            _reload = false;
            _revision = config == null ? 0 : EditorUtility.GetDirtyCount(config);
            if (config == null || _editor == null || _editor.target != config)
            {
                DestroyImmediate(_editor);
                _editor = config == null
                    ? null
                    : (ArtResourceConfigEditor)UnityEditor.Editor.CreateEditor(config, typeof(ArtResourceConfigEditor));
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
                "按目录或文件路径指定纹理导入参数。例如，同一目录中的 UI 图标和背景图可以使用不同的压缩格式。",
                EditorStyles.wordWrappedLabel);

            EditorGUILayout.LabelField("预设生效顺序", EditorStyles.boldLabel);
            EditorGUILayout.LabelField(
                "Unity 默认预设 → Spine 纹理预设（如适用）→ 自定义纹理设置\n" +
                "多个预设指定同一属性时，以最后应用的值为准。自定义预设排除的属性保留之前的设置。",
                EditorStyles.wordWrappedLabel);

            EditorGUILayout.LabelField("配置表的作用", EditorStyles.boldLabel);
            EditorGUILayout.LabelField(
                "配置表控制功能开关。每组选择一份纹理预设，在同一个路径列表里填写目录、文件或通配符。\n" +
                "启用后，首次导入且未携带 .meta 文件的纹理会自动应用匹配的预设。\n" +
                "点击「检查资源」只核对已有纹理。缺失的文件会直接跳过，配置仍然保留。",
                EditorStyles.wordWrappedLabel);

            EditorGUILayout.LabelField("路径匹配规则", EditorStyles.boldLabel);
            EditorGUILayout.LabelField(
                "目录包含全部子目录，子目录优先。文件路径只匹配指定目录内的文件，优先于目录规则。\n" +
                "每行填写一条完整路径，如 Assets/UI、Assets/UI/Gold.png 或 Assets/UI/Icon_*.png。\n" +
                "匹配时忽略大小写。文件名中 * 匹配零个或多个字符，? 匹配单个字符。\n" +
                "点击通配符旁的「定位」，会按文件名排序并定位第一张匹配的纹理。\n" +
                "多条不同的文件规则同时匹配一张纹理时，工具会提示冲突并跳过这张纹理。",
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
                // 每组默认折叠。只有展开时才绘制该预设的纹理路径。
                var label = new GUIContent($"{preset.name}（{group.Value.Count}）",
                    $"展开查看不符合预设 {AssetDatabase.GetAssetPath(preset)} 的纹理。");
                if (!EditorGUILayout.Foldout(_expandedPresets.Contains(preset), label, true))
                {
                    _expandedPresets.Remove(preset);
                    continue;
                }

                _expandedPresets.Add(preset);
                foreach (var path in group.Value)
                {
                    DrawResultPath(path);
                }
            }
        }

        private static void DrawResultPath(string path)
        {
            using var row = new EditorGUILayout.HorizontalScope();
            if (GUILayout.Button(new GUIContent(path, $"在 Project 窗口定位 {path}"), EditorStyles.label,
                GUILayout.MinWidth(0), GUILayout.ExpandWidth(true)))
            {
                ArtResourceConfigEditor.Ping(path);
            }

            ArtResourceConfigEditor.DrawPingButton(path);
        }
    }
}
