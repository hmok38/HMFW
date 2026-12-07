using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

[assembly: InternalsVisibleTo("HM.HMFW.Editor")]

namespace HMFW.Tools
{
    /// <summary>提供清单读取和类型名称转换方法，调用方负责保存和清理查询结果。</summary>
    public static class ClassDataUtility
    {
        internal const string Menu = "HMFW/收集框架子类";

        /// <summary>在主线程从 Resources 读取不带扩展名的 JSON 资源，缺失或解析失败时记录错误并返回 null。</summary>
        public static JToken LoadJson(string file)
        {
            // 显式重载必须重新读取对应文件，不能复用上一次解析的 JSON。
            var asset = Resources.Load<TextAsset>(file);
            if (asset == null)
            {
                Debug.LogError($"Resources 中缺少 {file}.json，请运行「{Menu}」生成。");
                return null;
            }

            try
            {
                return JToken.Parse(asset.text);
            }
            catch (JsonException e)
            {
                Debug.LogError($"{file}.json 解析失败：{e.Message} 请运行「{Menu}」。");
                return null;
            }
        }

        /// <summary>返回包含完整类型名和程序集短名的字符串，可用于按需解析类型。</summary>
        public static string GetTypeName(Type type) => $"{type.FullName}, {type.Assembly.GetName().Name}";

        /// <summary>逐条读取清单中的类型名称。跳过无效条目，不加载对应程序集。</summary>
        public static IEnumerable<string> LoadTypeNames(string file)
        {
            var entries = LoadJson(file);
            if (entries == null)
            {
                yield break;
            }
            if (!(entries is JArray names))
            {
                Debug.LogError($"{file}.json 必须是类型名称数组，请运行「{Menu}」。");
                yield break;
            }

            foreach (var entry in names)
            {
                var name = entry.Type == JTokenType.String ? (string)entry : null;
                int comma = name?.IndexOf(',') ?? -1;
                if (comma <= 0 || string.IsNullOrWhiteSpace(name.Substring(0, comma)) ||
                    string.IsNullOrWhiteSpace(name.Substring(comma + 1)))
                {
                    Debug.LogError($"{file}.json 中的类型名称无效：{entry}。请运行「{Menu}」。");
                    continue;
                }
                yield return name;
            }
        }

        /// <summary>从清单中的程序集限定名称提取短类名，嵌套类取最内层名称。</summary>
        public static string GetShortTypeName(string name)
        {
            int comma = name.IndexOf(',');
            int start = Math.Max(name.LastIndexOf('.', comma), name.LastIndexOf('+', comma)) + 1;
            return name.Substring(start, comma - start);
        }

        /// <summary>检查类型是否可赋给目标基类并通过公共无参构造函数创建，不创建实例。</summary>
        public static bool CanCreateInstance(Type type, Type baseType)
        {
            if (type == null || baseType == null || !baseType.IsAssignableFrom(type) || type.IsAbstract ||
                type.ContainsGenericParameters || type.GetConstructor(Type.EmptyTypes) == null)
            {
                Debug.LogError($"无法创建“{type}”，需要可实例化的 {baseType} 类型及公共无参构造函数。");
                return false;
            }
            return true;
        }

        /// <summary>按清单名称解析具体类型。热更程序集尚未加载时返回 null，调用方可以稍后重试。</summary>
        public static Type ResolveType(string name)
        {
            try
            {
                var type = Type.GetType(name, false);
                if (type != null && (type.IsAbstract || type.ContainsGenericParameters))
                {
                    Debug.LogError($"类型“{name}”不是具体类，请运行「{Menu}」。");
                    return null;
                }
                return type;
            }
            catch (FileNotFoundException)
            {
                // 部分运行环境在找不到热更程序集时会抛出异常。
                return null;
            }
            catch (Exception e) when (e is IOException || e is ArgumentException || e is TypeLoadException ||
                                      e is BadImageFormatException)
            {
                Debug.LogError($"解析“{name}”失败，请检查程序集及其依赖：{e.Message}");
                return null;
            }
        }
    }
}
