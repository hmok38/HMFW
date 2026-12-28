using System;
using System.IO;
using UnityEditor;

namespace HM.HMFW.Editor
{
    /// <summary>在主进程根据 Unity 即将创建的 .meta 文件记录新资源路径。</summary>
    internal sealed class ArtResourceCreationProcessor : AssetModificationProcessor
    {
        private static void OnWillCreateAsset(string path)
        {
            // 普通文件的创建通知不能说明是否随附了导入设置。创建阶段只检查配置文件是否存在。
            const string SUFFIX = ".meta";
            if (!path.EndsWith(SUFFIX, StringComparison.OrdinalIgnoreCase) ||
                AssetDatabase.IsAssetImportWorkerProcess())
            {
                return;
            }

            path = ArtResourceConfig.NormalizePath(path);
            if (path.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase) &&
                File.Exists(ArtResourceConfig.ASSET_PATH) && !File.Exists(path))
            {
                ArtResourcePostprocessor.RecordCreation(path.Substring(0, path.Length - SUFFIX.Length));
            }
        }
    }
}
