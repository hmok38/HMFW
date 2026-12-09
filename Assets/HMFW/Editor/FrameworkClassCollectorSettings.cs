using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace HMFW.Editor
{
    /// <summary>保存项目共享的同步复制目录。填写后，每次收集都会将相同的清单复制到该目录。</summary>
    [FilePath("ProjectSettings/HMFWClassCollector.asset", FilePathAttribute.Location.ProjectFolder)]
    internal sealed class FrameworkClassCollectorSettings : ScriptableSingleton<FrameworkClassCollectorSettings>
    {
        [SerializeField] private string _hotFolder = "";

        internal string HotFolder => _hotFolder;
        internal bool HasHotFolder => !string.IsNullOrEmpty(_hotFolder);

        /// <summary>检查输出目录，成功生成清单后保存本次使用的目录。</summary>
        internal void SaveAndCollect(string folder)
        {
            folder = Validate(folder);
            FrameworkClassCollector.Collect(folder);
            _hotFolder = folder;
            Save(true);
        }

        private static string Validate(string folder)
        {
            folder = (folder ?? "").Trim().Replace('\\', '/');
            if (folder.Length == 0) return "";
            folder = folder.TrimEnd('/');
            var parts = folder.Split('/');
            if (Path.IsPathRooted(folder) || parts.Any(part => string.IsNullOrWhiteSpace(part) ||
                part != part.Trim() || part.EndsWith(".", StringComparison.Ordinal) || part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                part.Equals("Resources", StringComparison.OrdinalIgnoreCase)))
            {
                throw new ArgumentException("请填写项目内的相对目录，并避开 Resources 目录。");
            }
            return folder;
        }
    }
}
