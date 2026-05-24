using System;
using System.IO;
using System.Linq;
using Spectre.Console;
using Spectre.Console.Cli;
using System.ComponentModel;
using ICSharpCode.SharpZipLib.Zip.Compression;
using ICSharpCode.SharpZipLib.Zip.Compression.Streams;
using System.IO.Compression;

public sealed class DecryptSettings : CommandSettings
{
    [CommandArgument(0, "input")]
    [Description("Input .ct or .cetrainer file")]
    public string Input { get; init; } = string.Empty;

    [CommandOption("-o|--output")]
    [Description("Output file name (optional)")]
    public string? Output { get; init; }
}


class CEArchive
{
    private static byte[] DecompressDeflate(byte[] bytes)
    {
        using var memory = new MemoryStream(bytes);
        using var output = new MemoryStream();
        using var deflate = new DeflateStream(memory, CompressionMode.Decompress);
        deflate.CopyTo(output);
        deflate.Close();
        return output.ToArray();
    }
    public readonly record struct CEArchiveFile(string Name, string Folder, byte[] Data);

    public Dictionary<string, CEArchiveFile> Files { get; } = new Dictionary<string, CEArchiveFile>();

    public CEArchive(byte[] data)
    {
        int fileCount = BitConverter.ToInt32(data, 0);
        var inflated = DecompressDeflate(data[4..]).AsSpan();
        int offset = 0;

        for (int i = 0; i < fileCount; i++)
        {
            int nameSize = BitConverter.ToInt32(inflated[offset..]);
            offset += sizeof(int);
            string name = System.Text.Encoding.UTF8.GetString(inflated[offset..(offset + nameSize)]);
            offset += nameSize;

            int folderSize = BitConverter.ToInt32(inflated[offset..]);
            offset += sizeof(int);
            string folder = System.Text.Encoding.UTF8.GetString(inflated[offset..(offset + folderSize)]);
            offset += folderSize;

            int dataSize = BitConverter.ToInt32(inflated[offset..]);
            offset += sizeof(int);
            var fileData = inflated[offset..(offset + dataSize)].ToArray();
            offset += dataSize;

            Files.Add(Path.Combine(folder, name), new(name, folder, fileData));
        }

    }

    public void SaveFiles(string directoryPath)
    {
        if (!Directory.Exists(directoryPath))
        {
            Directory.CreateDirectory(directoryPath);
        }

        foreach (var ceArchiveFile in Files.Values)
        {
            var path = Path.Combine(directoryPath, ceArchiveFile.Folder);
            if (!string.IsNullOrEmpty(ceArchiveFile.Folder))
            {
                Directory.CreateDirectory(path);
            }
            File.WriteAllBytes(Path.Combine(path, ceArchiveFile.Name), ceArchiveFile.Data);
        }
    }

}



// 加密相关已移除，程序仅保留解密与解包功能以提高发布可靠性
// 解密命令
public sealed class DecryptCommand : Command<DecryptSettings>
{
    public override int Execute(CommandContext context, DecryptSettings settings)
    {
        return Processor.RunDecryptFile(settings.Input, settings.Output);
    }
}

static class Processor
{
        // P/Invoke for resource extraction
        [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr LoadLibraryEx(string lpFileName, IntPtr hFile, uint dwFlags);
        [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr FindResource(IntPtr hModule, string lpName, IntPtr lpType);
        [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr LoadResource(IntPtr hModule, IntPtr hResInfo);
        [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr LockResource(IntPtr hResData);
        [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
        private static extern uint SizeofResource(IntPtr hModule, IntPtr hResInfo);
        [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool FreeLibrary(IntPtr hModule);
        private const uint LOAD_LIBRARY_AS_DATAFILE = 0x00000002;
        private static readonly IntPtr RT_RCDATA = new IntPtr(10);

        public static int RunUnpackExe(string exePath, string? outputDir)
        {
            if (!File.Exists(exePath))
            {
                Console.WriteLine("文件不存在");
                return 1;
            }

            var h = LoadLibraryEx(exePath, IntPtr.Zero, LOAD_LIBRARY_AS_DATAFILE);
            if (h == IntPtr.Zero)
            {
                Console.WriteLine("无法加载文件资源为数据文件");
                return 2;
            }

            try
            {
                var res = FindResource(h, "ARCHIVE", RT_RCDATA);
                if (res == IntPtr.Zero)
                {
                    Console.WriteLine("找不到 ARCHIVE 资源");
                    return 3;
                }

                var hRes = LoadResource(h, res);
                var size = (int)SizeofResource(h, res);
                var ptr = LockResource(hRes);
                var data = new byte[size];
                System.Runtime.InteropServices.Marshal.Copy(ptr, data, 0, size);

                // Parse CE archive and extract CET_TRAINER.CETRAINER if present
                try
                {
                    var ce = new CEArchive(data);
                    if (ce.Files.TryGetValue(Path.Combine("", "CET_TRAINER.CETRAINER"), out var file))
                    {
                        var outPath = outputDir != null ? Path.Combine(outputDir, "CET_TRAINER.CETRAINER") : "CET_TRAINER.CETRAINER";
                        File.WriteAllBytes(outPath, file.Data);
                        Console.WriteLine($"Extracted: {outPath}");
                        return 0;
                    }
                    else
                    {
                        // try to find by name without folder
                        var found = ce.Files.Values.FirstOrDefault(f => f.Name.Equals("CET_TRAINER.CETRAINER", StringComparison.OrdinalIgnoreCase));
                        if (!found.Equals(default(CEArchive.CEArchiveFile)))
                        {
                            var outPath = outputDir != null ? Path.Combine(outputDir, found.Name) : found.Name;
                            File.WriteAllBytes(outPath, found.Data);
                            Console.WriteLine($"Extracted: {outPath}");
                            return 0;
                        }
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"解析 ARCHIVE 失败: {ex.Message}");
                }

                // fallback: save raw resource
                var fallback = outputDir != null ? Path.Combine(outputDir, Path.GetFileNameWithoutExtension(exePath) + ".ARCHIVE") : Path.GetFileNameWithoutExtension(exePath) + ".ARCHIVE";
                File.WriteAllBytes(fallback, data);
                Console.WriteLine($"保存原始 ARCHIVE 到: {fallback}");
                return 0;
            }
            finally
            {
                FreeLibrary(h);
            }
        }

        /// <summary>
        /// 检查给定文件：打印解密后前 64 字节以及 CHEAT 头信息（用于比对）
        /// </summary>
        public static int RunInspect(string path)
        {
            try
            {
                if (!File.Exists(path)) { Console.WriteLine("文件不存在"); return 1; }
                var raw = File.ReadAllBytes(path);
                var dec = DecryptCeTrainer(raw);
                Console.WriteLine($"文件: {path}");
                Console.WriteLine($"大小: {raw.Length:N0} bytes");
                Console.WriteLine($"解密后（前64字节）: {BitConverter.ToString(dec.Take(64).ToArray()).Replace('-', ' ')}");
                if (dec.Length >= 5 && dec.Take(5).SequenceEqual(System.Text.Encoding.ASCII.GetBytes("CHEAT")))
                {
                    Console.WriteLine("+ 检测到 'CHEAT' 头");
                    if (dec.Length >= 9)
                    {
                        uint compSize = BitConverter.ToUInt32(dec, 5);
                        Console.WriteLine($"+ 声明的压缩块大小: {compSize} bytes");
                    }
                }
                return 0;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"检查失败: {ex.Message}");
                return 2;
            }
        }

    public static int RunDecryptFile(string input, string? output)
    {
        if (!File.Exists(input))
        {
            AnsiConsole.MarkupLine($"[red]错误: 文件不存在: {Markup.Escape(input)}[/]");
            return 1;
        }

        var raw = File.ReadAllBytes(input);
        Console.WriteLine($"文件: {input}");
        Console.WriteLine($"大小: {raw.Length:N0} bytes");

        Console.WriteLine("1/2: 执行 3-way XOR 解密...");
        var decrypted = DecryptCeTrainer(raw);
        Console.WriteLine($"  + XOR 解密完成 ({decrypted.Length:N0} bytes)");
        var header = decrypted.Take(5).ToArray();
        Console.WriteLine($"  + 解密后文件头: {BitConverter.ToString(header).Replace('-', ' ')}");

        Console.WriteLine("2/2: 尝试解压...");
        var result = Decompress(decrypted);
        if (result == null)
        {
            Console.WriteLine("[-] 所有解压方式均失败");
            Console.WriteLine("可能原因:");
            Console.WriteLine("    1. 文件不是 CE 标准保护格式");
            Console.WriteLine("    2. 使用了新版/自定义加密");
            Console.WriteLine("    3. 文件已损坏");
            return 2;
        }

        var outName = output ?? Path.ChangeExtension(input, "_decrypted.xml");
        File.WriteAllBytes(outName, result);

        Console.WriteLine("");
        Console.WriteLine($"✓ 解密成功! 已保存: {outName}");
        Console.WriteLine($"    原始大小: {raw.Length:N0} bytes");
        Console.WriteLine($"    解密大小: {decrypted.Length:N0} bytes");
        Console.WriteLine($"    解压大小: {result.Length:N0} bytes");

        return 0;
    }

    // 加密功能已移除。

    public static byte[] DecryptCeTrainer(byte[] data)
    {
        var b = (byte[])data.Clone();
        for (int j = 2; j < b.Length; j++)
            b[j] ^= b[j - 2];
        for (int j = b.Length - 2; j >= 0; j--)
            b[j] ^= b[j + 1];
        byte key = 0xCE;
        for (int j = 0; j < b.Length; j++)
        {
            b[j] = (byte)(b[j] ^ key);
            key = (byte)((key + 1) & 0xFF);
        }
        return b;
    }

    public static byte[]? Decompress(byte[] data)
    {
        static byte[]? TryInflate(byte[] src, bool noHeader)
        {
            try
            {
                using var ms = new MemoryStream(src);
                var inflater = new Inflater(noHeader);
                using var iis = new InflaterInputStream(ms, inflater);
                using var outMs = new MemoryStream();
                iis.CopyTo(outMs);
                return outMs.ToArray();
            }
            catch
            {
                return null;
            }
        }

        if (data.Length >= 5 && data.Take(5).SequenceEqual(System.Text.Encoding.ASCII.GetBytes("CHEAT")))
        {
            Console.WriteLine("+ 检测到 'CHEAT' 头 (新格式)");
            // Python 尝试 raw-deflate first (zlib.decompress(..., -15)),
            // 所以这里先用 noHeader=true（raw）尝试。
            var try1 = TryInflate(data.Skip(5).ToArray(), true);
            if (try1 != null)
                return try1.Length > 4 ? try1.Skip(4).ToArray() : try1;

            try
            {
                if (data.Length >= 9)
                {
                    uint compressedSize = BitConverter.ToUInt32(data, 5);
                    Console.WriteLine($"+ 读取到压缩大小: {compressedSize} bytes");
                    if (9 + compressedSize <= data.Length)
                    {
                        var comp = data.Skip(9).Take((int)compressedSize).ToArray();
                        var dec = TryInflate(comp, true);
                        if (dec != null)
                            return dec.Length > 4 ? dec.Skip(4).ToArray() : dec;
                    }
                    else
                    {
                        Console.WriteLine($"- 声明的压缩块超出文件边界: {compressedSize} > {data.Length - 9}");
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"- 新格式解压失败: {ex.Message}");
            }
        }

        Console.WriteLine("? 没有 'CHEAT' 头，尝试直接解压...");

        var r1 = TryInflate(data, false);
        if (r1 != null) return r1;
        var r2 = TryInflate(data, true);
        if (r2 != null) return r2;
        if (data.Length > 4)
        {
            var r3 = TryInflate(data.Skip(4).ToArray(), true);
            if (r3 != null) return r3;
        }

        return null;
    }
}

class Program
{
    static int Main(string[] args)
    {
            var app = new CommandApp();
        app.Configure(config =>
        {
            config.SetApplicationName("CTDecrypt");
            config.AddCommand<DecryptCommand>("decrypt");
            // 加密命令已移除，发布版仅保留解密/解包/检查功能
        });

        if (args.Length == 0)
        {
            AnsiConsole.Write(new FigletText("CTDecrypt"));

            while (true)
            {
                var choice = AnsiConsole.Prompt(
                    new SelectionPrompt<string>()
                        .Title("请选择操作:")
                .AddChoices(new[] { "Decrypt (解密)", "Unpack EXE (解包 EXE)", "Inspect (检查文件)", "Exit (退出)" })
                );

                if (choice.StartsWith("Decrypt"))
                {
                    var input = AnsiConsole.Prompt(new TextPrompt<string>("输入要解密的文件路径:").Validate(path => File.Exists(path) ? ValidationResult.Success() : ValidationResult.Error("文件不存在")));
                    var output = AnsiConsole.Prompt(new TextPrompt<string>("输出文件 (留空使用默认):").AllowEmpty());
                    if (string.IsNullOrWhiteSpace(output)) output = null;
                    Processor.RunDecryptFile(input, output);
                }
                else if (choice.StartsWith("Unpack"))
                {
                    var input = AnsiConsole.Prompt(new TextPrompt<string>("输入要解包的 EXE 路径:").Validate(path => File.Exists(path) ? ValidationResult.Success() : ValidationResult.Error("文件不存在")));
                    var output = AnsiConsole.Prompt(new TextPrompt<string>("输出目录 (留空使用当前目录):").AllowEmpty());
                    if (string.IsNullOrWhiteSpace(output)) output = null;
                    Processor.RunUnpackExe(input, output);
                }
                else if (choice.StartsWith("Inspect"))
                {
                    var input = AnsiConsole.Prompt(new TextPrompt<string>("输入要检查的文件路径:").Validate(path => File.Exists(path) ? ValidationResult.Success() : ValidationResult.Error("文件不存在")));
                    Processor.RunInspect(input);
                }
                else if (choice.StartsWith("Unpack"))
                {
                    var input = AnsiConsole.Prompt(new TextPrompt<string>("输入要解包的 EXE 路径:").Validate(path => File.Exists(path) ? ValidationResult.Success() : ValidationResult.Error("文件不存在")));
                    var output = AnsiConsole.Prompt(new TextPrompt<string>("输出目录 (留空使用当前目录):").AllowEmpty());
                    if (string.IsNullOrWhiteSpace(output)) output = null;
                    Processor.RunUnpackExe(input, output);
                }
                else
                {
                    break;
                }

                var again = AnsiConsole.Prompt(new SelectionPrompt<string>().AddChoices(new[] { "继续", "退出" }));
                if (again == "退出") break;
            }

            return 0;
        }

        // 支持简单的命令行：decrypt/unpack/inspect
        if (args.Length > 0)
        {
            var cmd = args[0].ToLowerInvariant();
            try
            {
                if (cmd == "decrypt")
                {
                    if (args.Length < 2) { Console.WriteLine("Usage: decrypt <input> [-o output]"); return 1; }
                    string input = args[1];
                    string? output = null;
                    for (int i = 2; i < args.Length; i++)
                    {
                        if ((args[i] == "-o" || args[i] == "--output") && i + 1 < args.Length) { output = args[i + 1]; i++; }
                    }
                    return Processor.RunDecryptFile(input, output);
                }
                else if (cmd == "unpack")
                {
                    if (args.Length < 2) { Console.WriteLine("Usage: unpack <exe> [outDir]"); return 1; }
                    var input = args[1];
                    string? outDir = args.Length >= 3 ? args[2] : null;
                    return Processor.RunUnpackExe(input, outDir);
                }
                else if (cmd == "inspect")
                {
                    if (args.Length < 2) { Console.WriteLine("Usage: inspect <file>"); return 1; }
                    return Processor.RunInspect(args[1]);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"命令执行失败: {ex.Message}");
                return 2;
            }
        }

        // Inspect command: print decrypted (post-XOR, pre-decompress) header and first bytes for a given file
        if (args.Length > 0 && args[0].Equals("inspect", StringComparison.OrdinalIgnoreCase))
        {
            if (args.Length < 2)
            {
                Console.WriteLine("Usage: inspect <file>");
                return 1;
            }
            var path = args[1];
            if (!File.Exists(path)) { Console.WriteLine("文件不存在"); return 2; }
            var raw = File.ReadAllBytes(path);
            var dec = Processor.DecryptCeTrainer(raw);
            Console.WriteLine($"文件: {path}");
            Console.WriteLine($"大小: {raw.Length:N0} bytes");
            Console.WriteLine($"解密后（前64字节）: {BitConverter.ToString(dec.Take(64).ToArray()).Replace('-', ' ')}");
            if (dec.Length >= 5 && dec.Take(5).SequenceEqual(System.Text.Encoding.ASCII.GetBytes("CHEAT")))
            {
                Console.WriteLine("+ 检测到 'CHEAT' 头");
                if (dec.Length >= 9)
                {
                    uint compSize = BitConverter.ToUInt32(dec, 5);
                    Console.WriteLine($"+ 声明的压缩块大小: {compSize} bytes");
                }
            }
            return 0;
        }

        return app.Run(args);
    }
}
