using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace AIReviewMod.Core
{
    /// <summary>
    /// Embedded UTF-8 defaults plus user-editable TXT prompts. Initialize on the Unity
    /// main thread before background reads (Application.persistentDataPath is a Unity API).
    /// The build must embed each legacy MD as AIReviewMod.Prompts.&lt;legacy filename&gt;.
    /// Existing external files are never overwritten, including invalid files.
    /// </summary>
    public static class PromptStore
    {
        private const int MaxBytes = 256 * 1024;
        private const string ResourcePrefix = "AIReviewMod.Prompts.";
        private static readonly object Gate = new object();
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
        private static readonly string[] Names = {
            "prompt.md", "prompt_press_reaction.md", "prompt_release_review.md",
            "prompt_media_preview.md", "prompt_release_media_comment.md"
        };
        private static readonly Dictionary<string, string> Defaults =
            new Dictionary<string, string>(StringComparer.Ordinal);
        private static bool initialized;
        private static string directoryPath;
        private static string initializationStatus = "提示词尚未初始化。";
        private static string readStatus = "";

        public static string DirectoryPath
        {
            get { lock (Gate) { Initialize(); return directoryPath; } }
        }

        public static string Status
        {
            get
            {
                lock (Gate)
                {
                    return initializationStatus +
                        (readStatus.Length == 0 ? "" : " " + readStatus);
                }
            }
        }

        /// <summary>
        /// Idempotently load all embedded defaults and export missing TXT files.
        /// Missing/broken embedded resources are packaging errors and are not hidden.
        /// Export failures are reported by Status; Read only falls back if TXT is absent.
        /// </summary>
        public static void Initialize()
        {
            lock (Gate)
            {
                if (initialized) return;
                try
                {
                    // Load everything before exporting: a broken package must not leave
                    // a partially exported set of defaults behind.
                    var loaded = new Dictionary<string, string>(StringComparer.Ordinal);
                    foreach (string name in Names)
                    {
                        using (Stream stream = typeof(PromptStore).Assembly.GetManifestResourceStream(ResourcePrefix + name))
                        {
                            if (stream == null)
                                throw new InvalidDataException("缺少内嵌提示词资源：" + ResourcePrefix + name);
                            loaded.Add(name, ReadText(stream, ResourcePrefix + name));
                        }
                    }

                    string persistentPath = Application.persistentDataPath;
                    if (String.IsNullOrEmpty(persistentPath))
                        throw new IOException("Application.persistentDataPath 为空。无法确定外置提示词目录。");
                    directoryPath = Path.Combine(Path.Combine(persistentPath, "AIReviewMod"), "prompts");
                    Defaults.Clear();
                    foreach (KeyValuePair<string, string> entry in loaded)
                        Defaults.Add(entry.Key, entry.Value);

                    var warnings = new List<string>();
                    foreach (string name in Names)
                    {
                        string path = ExternalPath(name);
                        try
                        {
                            Directory.CreateDirectory(directoryPath);
                            // Do not use File.Exists followed by WriteAllText: CreateNew
                            // is the atomic no-overwrite operation, including racing writers.
                            using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                            {
                                byte[] bytes = Utf8.GetBytes(Defaults[name]);
                                stream.Write(bytes, 0, bytes.Length);
                                stream.Flush();
                            }
                        }
                        catch (IOException ex)
                        {
                            if (!File.Exists(path))
                                warnings.Add(Path.GetFileName(path) + " 导出失败：" + ex.Message);
                            // Existing files (including a concurrent creator) are authoritative.
                            // Read validates them; do not silently substitute the embedded text.
                        }
                        catch (UnauthorizedAccessException ex)
                        {
                            warnings.Add(Path.GetFileName(path) + " 导出失败：" + ex.Message);
                        }
                        catch (System.Security.SecurityException ex)
                        {
                            warnings.Add(Path.GetFileName(path) + " 导出失败：" + ex.Message);
                        }
                    }
                    initializationStatus = warnings.Count == 0
                        ? "提示词已初始化；优先读取外置 TXT（上限 256 KiB）。"
                        : "提示词已初始化，但部分外置 TXT 未能导出；仅缺文件时使用内置默认值。 " + String.Join("；", warnings.ToArray());
                    initialized = true;
                }
                catch (Exception ex)
                {
                    initializationStatus = "提示词初始化失败：" + ex.Message;
                    throw;
                }
            }
        }

        /// <summary>
        /// Accepts one of the five original MD filenames, without directory components.
        /// Throws for an existing empty, whitespace-only, oversized, invalid UTF-8 or
        /// unreadable TXT. Only FileNotFound/DirectoryNotFound permits embedded fallback.
        /// </summary>
        public static string Read(string legacyFileName)
        {
            lock (Gate)
            {
                if (legacyFileName == null || Array.IndexOf(Names, legacyFileName) < 0)
                    throw new ArgumentException("未知提示词文件名；请使用原始 MD 文件名（不含路径）。", "legacyFileName");
                Initialize();
                string path = ExternalPath(legacyFileName);
                try
                {
                    using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                    {
                        string text = ReadText(stream, path);
                        readStatus = "";
                        return text;
                    }
                }
                catch (FileNotFoundException)
                {
                    return Fallback(legacyFileName, path);
                }
                catch (DirectoryNotFoundException)
                {
                    return Fallback(legacyFileName, path);
                }
                catch (Exception ex)
                {
                    readStatus = "外置提示词读取失败（未回退）：" + path + "：" + ex.Message;
                    throw;
                }
            }
        }

        private static string ExternalPath(string name)
        {
            return Path.Combine(directoryPath, Path.GetFileNameWithoutExtension(name) + ".txt");
        }

        private static string Fallback(string name, string path)
        {
            readStatus = "外置提示词缺失，正在使用内置默认值：" + path;
            return Defaults[name];
        }

        private static string ReadText(Stream stream, string label)
        {
            // Count raw bytes, not decoded chars. Read one extra byte to detect a file
            // growing after opening and to bound memory use even for non-seekable streams.
            byte[] buffer = new byte[MaxBytes + 1];
            int count = 0;
            while (count < buffer.Length)
            {
                int read = stream.Read(buffer, count, buffer.Length - count);
                if (read == 0) break;
                count += read;
            }
            if (count > MaxBytes)
                throw new InvalidDataException("提示词超过 256 KiB：" + label);
            int offset = count >= 3 && buffer[0] == 0xEF && buffer[1] == 0xBB && buffer[2] == 0xBF ? 3 : 0;
            string text = Utf8.GetString(buffer, offset, count - offset);
            if (String.IsNullOrWhiteSpace(text))
                throw new InvalidDataException("提示词为空或仅含空白：" + label);
            return text;
        }
    }
}
