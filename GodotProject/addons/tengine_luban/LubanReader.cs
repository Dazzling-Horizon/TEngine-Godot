using System;
using System.IO;
using Luban;
using FileAccess = Godot.FileAccess;

namespace TEngine;

/// <summary>Loads Luban cs-bin tables from Godot's virtual filesystem, including exported PCKs.</summary>
public static class LubanReader
{
    public static T Load<T>(string directory, Func<Func<string, ByteBuf>, T> create, Func<string, string>? resolve = null)
    {
        string? path = null;
        ByteBuf? current = null;

        void CheckConsumed()
        {
            if (current != null && current.Remaining != 0)
                throw new InvalidDataException($"配置与生成代码不一致，剩余 {current.Remaining} 字节。");
        }

        ByteBuf Read(string name)
        {
            CheckConsumed();
            path = $"{directory.TrimEnd('/')}/{name}.bytes";
            using var file = FileAccess.Open(resolve?.Invoke(path) ?? path, FileAccess.ModeFlags.Read);
            if (file == null)
                throw new IOException($"无法读取文件，Godot 返回 {FileAccess.GetOpenError()}。");
            var length = file.GetLength();
            if (length == 0 || length > int.MaxValue) throw new InvalidDataException("文件长度无效。");
            var bytes = file.GetBuffer((long)length);
            if ((ulong)bytes.Length != length) throw new EndOfStreamException("文件读取不完整。");
            return current = new ByteBuf(bytes);
        }

        try
        {
            var tables = create(Read);
            CheckConsumed();
            return tables;
        }
        catch (Exception error)
        {
            var reason = error is Luban.SerializationException
                ? "数据不完整或格式不匹配，请重新导表。"
                : error.Message;
            throw new InvalidDataException($"Luban 读表失败  {path ?? directory}\n{reason}", error);
        }
    }
}
