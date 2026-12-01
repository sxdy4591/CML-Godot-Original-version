// 玩家在 FileDialog 里选定的文件, 安卓上是 SAF 的 content:// URI(原样返回, 不是路径).
// System.IO 对它既不认也不报错: File.Copy 会先让 SAF 建好那个文档, 然后把内容"写"到一个
// 不存在的本地路径上 —— 结果就是玩家拿到一个 0 字节的存档, 而且整个过程不抛异常.
// Godot 的 FileAccess 在安卓上经 ContentResolver 打开 URI, 所以平台差异收敛在这里:
// 逻辑层只看得到"读用户文件 / 写用户文件"两个委托, 不引用任何 Godot 类型.
using System;
using System.IO;
using Godot;

namespace CML.Bridge;

public static class DocumentFiles
{
    static bool 是Uri(string path) => path.Contains("://");

    public static byte[] Read(string path)
        => 是Uri(path) ? 读Uri(path) : File.ReadAllBytes(path);

    public static void Write(string path, byte[] bytes)
    {
        if (!是Uri(path))
        {
            File.WriteAllBytes(path, bytes);
            return;
        }
        using var file = 打开(path, Godot.FileAccess.ModeFlags.Write);
        file.StoreBuffer(bytes);
    }

    static byte[] 读Uri(string uri)
    {
        using var file = 打开(uri, Godot.FileAccess.ModeFlags.Read);
        return file.GetBuffer((long)file.GetLength());
    }

    // FileAccess.Open 返回 null 时 GetOpenError() 才有意义. 契约不允许静默兜底,
    // 这里把平台给的原因带进异常, 玩家看到的是"没有权限", 而不是一份空存档.
    static Godot.FileAccess 打开(string uri, Godot.FileAccess.ModeFlags mode)
    {
        var file = Godot.FileAccess.Open(uri, mode);
        if (file == null) throw new IOException($"无法打开 {uri}: {Godot.FileAccess.GetOpenError()}");
        return file;
    }
}
