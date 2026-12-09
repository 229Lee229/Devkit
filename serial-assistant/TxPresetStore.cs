using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;

namespace SerialAssistant
{
    [DataContract]
    internal sealed class TxPreset
    {
        public TxPreset()
        {
            CodePage = 65001;
        }

        [DataMember(IsRequired = true)]
        public string Name { get; set; }

        [DataMember(IsRequired = true)]
        public string Payload { get; set; }

        [DataMember(IsRequired = true)]
        public bool Hexadecimal { get; set; }

        [DataMember(IsRequired = true)]
        public bool AppendCrLf { get; set; }

        [DataMember(IsRequired = true)]
        public int CodePage { get; set; }
    }

    internal sealed class TxPresetStore
    {
        private const int ReplaceExisting = 0x1;
        private const int WriteThrough = 0x8;
        private static readonly object CommitLock = new object();
        private readonly string filePath;

        public TxPresetStore()
            : this(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "SerialAssistant", "tx-presets.json"))
        {
        }

        internal TxPresetStore(string path)
        {
            filePath = Path.GetFullPath(path);
        }

        public List<TxPreset> Load()
        {
            try
            {
                using (var input = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
                {
                    var serializer = new DataContractJsonSerializer(typeof(PresetFile));
                    var data = (PresetFile)serializer.ReadObject(input);
                    if (data == null)
                        throw new InvalidDataException("指令预设文件格式无效。");
                    Validate(data.Presets);
                    return data.Presets;
                }
            }
            catch (FileNotFoundException)
            {
                return new List<TxPreset>();
            }
            catch (DirectoryNotFoundException)
            {
                return new List<TxPreset>();
            }
            catch (SerializationException ex)
            {
                throw new InvalidDataException("指令预设文件格式无效。", ex);
            }
        }

        public void Save(IList<TxPreset> presets)
        {
            Validate(presets);
            string directory = Path.GetDirectoryName(filePath);
            Directory.CreateDirectory(directory);
            string temporaryFile = Path.Combine(directory, ".tx-presets-" + Guid.NewGuid().ToString("N") + ".tmp");

            try
            {
                using (var output = new FileStream(temporaryFile, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    var serializer = new DataContractJsonSerializer(typeof(PresetFile));
                    serializer.WriteObject(output, new PresetFile { Presets = new List<TxPreset>(presets) });
                    output.Flush(true);
                }

                // Serialize commits in this process and replace the file with a single same-volume rename.
                lock (CommitLock)
                {
                    if (!MoveFileEx(temporaryFile, filePath, ReplaceExisting | WriteThrough))
                    {
                        var error = new Win32Exception(Marshal.GetLastWin32Error());
                        throw new IOException("无法替换指令预设文件：" + error.Message, error);
                    }
                }
            }
            finally
            {
                try
                {
                    File.Delete(temporaryFile);
                }
                catch (IOException)
                {
                    // Preserve the original save error if temporary-file cleanup fails.
                }
                catch (UnauthorizedAccessException)
                {
                    // Preserve the original save error if temporary-file cleanup fails.
                }
            }
        }

        private static void Validate(IList<TxPreset> presets)
        {
            if (presets == null)
                throw new InvalidDataException("指令预设列表缺失。");

            foreach (TxPreset preset in presets)
            {
                if (preset == null || String.IsNullOrWhiteSpace(preset.Name) || preset.Payload == null ||
                    (preset.Payload.Length == 0 && !preset.AppendCrLf))
                    throw new InvalidDataException("指令预设缺少名称或有效的发送内容。");

                if (preset.CodePage <= 0)
                    throw new InvalidDataException("指令预设中的文本编码无效。");
                try
                {
                    Encoding.GetEncoding(preset.CodePage);
                }
                catch (ArgumentException ex)
                {
                    throw new InvalidDataException("指令预设中的文本编码无效。", ex);
                }
                catch (NotSupportedException ex)
                {
                    throw new InvalidDataException("指令预设中的文本编码无效。", ex);
                }
            }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool MoveFileEx(string sourcePath, string destinationPath, int flags);

        [DataContract]
        private sealed class PresetFile
        {
            [DataMember(IsRequired = true)]
            public List<TxPreset> Presets { get; set; }
        }
    }
}
