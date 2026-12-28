using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace TEngine;

public enum LogLevel { Debug, Info, Warning, Error }
public readonly record struct LogRecord(DateTimeOffset Time, LogLevel Level, string Message);

/// <summary>Bounded diagnostic history and rotating UTF-8 file. Safe for exception callbacks.</summary>
public sealed class LogModule : Module
{
    private readonly Queue<LogRecord> _recent = new();
    private readonly object _gate = new();
    private string? _file;
    private long _limit = 1048576;
    public LogLevel Minimum { get; set; } = LogLevel.Info;
    public string? FileError { get; private set; }
    public override int Priority => 200;
    public void Configure(string path, long maxBytes = 1048576)
    {
        if (maxBytes < 128) throw new ArgumentOutOfRangeException(nameof(maxBytes));
        lock (_gate) { _file = Path.GetFullPath(path); _limit = maxBytes; FileError = null; }
    }
    public LogRecord[] Snapshot() { lock (_gate) return _recent.ToArray(); }
    public void Write(LogLevel level, string message)
    {
        if (level < Minimum) return;
        lock (_gate)
        {
            var entry = new LogRecord(DateTimeOffset.UtcNow, level, message.Length > 8192 ? message[..8192] : message);
            if (_recent.Count >= 512) _recent.Dequeue();
            _recent.Enqueue(entry);
            if (_file == null) return;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
                string line = $"[{entry.Time:O}] [{level}] {entry.Message.ReplaceLineEndings(" ")}\n";
                if (File.Exists(_file) && new FileInfo(_file).Length + Encoding.UTF8.GetByteCount(line) > _limit)
                    File.Move(_file, _file + ".1", true);
                File.AppendAllText(_file, line);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                FileError = error.Message;
                _file = null;
            }
        }
    }
    private void Unhandled(object sender, UnhandledExceptionEventArgs e) => Write(LogLevel.Error, e.ExceptionObject.ToString() ?? "Unhandled exception");
    private void Unobserved(object? sender, System.Threading.Tasks.UnobservedTaskExceptionEventArgs e) => Write(LogLevel.Error, e.Exception.ToString());
    public override void OnInit()
    {
        AppDomain.CurrentDomain.UnhandledException += Unhandled;
        System.Threading.Tasks.TaskScheduler.UnobservedTaskException += Unobserved;
    }
    public override void Shutdown()
    {
        AppDomain.CurrentDomain.UnhandledException -= Unhandled;
        System.Threading.Tasks.TaskScheduler.UnobservedTaskException -= Unobserved;
    }
}

public static class Log
{
    private static LogModule Sink => ModuleSystem.GetModule<LogModule>();
    public static void Debug(string text) => Sink.Write(LogLevel.Debug, text);
    public static void Info(string text) => Sink.Write(LogLevel.Info, text);
    public static void Warning(string text) => Sink.Write(LogLevel.Warning, text);
    public static void Error(string text) => Sink.Write(LogLevel.Error, text);
    public static void Exception(Exception error) => Error(error.ToString());
}
