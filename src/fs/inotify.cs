#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using System.Threading;

public static class @fs_inotify
{
    public sealed class NativeWatch
    {
        internal readonly object Gate = new();
        internal readonly Queue<(string Kind, string Name)> Events = new();
        internal readonly List<FileSystemWatcher> Sources = new();
        internal TaskCompletionSource? Waiter;
        internal Exception? Error;
        internal bool Closed;
        internal CancellationTokenRegistration Cleanup;
        internal string Last = "";
        internal void Push(string kind, string name)
        {
            TaskCompletionSource? waiter;
            lock (Gate)
            {
                if (Closed) return;
                Events.Enqueue((kind, name.Replace(Path.DirectorySeparatorChar, '/')));
                waiter = Waiter; Waiter = null;
            }
            waiter?.TrySetResult();
        }
        internal void Fail(Exception error)
        {
            TaskCompletionSource? waiter;
            lock (Gate) { if (Closed) return; Error ??= error; waiter = Waiter; Waiter = null; }
            waiter?.TrySetResult();
        }
    }
    public static NativeWatch watchOpen(string path, string basename, bool recursive)
    {
        if (string.IsNullOrEmpty(path)) throw new ArgumentException("Path is empty");
        string full = Path.GetFullPath(path);
        FileAttributes attributes;
        try { attributes = File.GetAttributes(full); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { throw @fs.Translate(e, full); }
        bool folder = (attributes & FileAttributes.Directory) != 0;
        var watch = new NativeWatch();
        try
        {
            if (folder) Attach(watch, full, recursive, false, basename);
            string? parent = Path.GetDirectoryName(full);
            if (parent is not null) Attach(watch, parent, false, true, Path.GetFileName(full));
            foreach (var source in watch.Sources) source.EnableRaisingEvents = true;
            if (SynchronizationContext.Current is IServiceProvider provider &&
                provider.GetService(typeof(CancellationToken)) is CancellationToken end)
                watch.Cleanup = end.Register(() => watchClose(watch));
            return watch;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { watchClose(watch); throw @fs.Translate(e, full); }
        catch { watchClose(watch); throw; }
    }
    private static void Attach(NativeWatch watch, string directory, bool recursive, bool parent, string basename)
    {
        var source = new FileSystemWatcher(directory)
        {
            IncludeSubdirectories = recursive,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Attributes | NotifyFilters.Size | NotifyFilters.CreationTime
        };
        watch.Sources.Add(source);
        source.Changed += (_, e) => { if (!parent || e.Name == basename) watch.Push("change", parent ? basename : e.Name ?? ""); };
        source.Created += (_, e) => { if (!parent || e.Name == basename) watch.Push("rename", parent ? basename : e.Name ?? ""); };
        source.Deleted += (_, e) => { if (!parent || e.Name == basename) watch.Push("rename", parent ? basename : e.Name ?? ""); };
        source.Renamed += (_, e) => {
            if (!parent || e.OldName == basename) watch.Push("rename", parent ? basename : e.OldName ?? "");
            if (!parent || e.Name == basename) watch.Push("rename", parent ? basename : e.Name ?? "");
        };
        source.Error += (_, e) => watch.Fail(@fs.Translate(e.GetException(), directory));
    }
    public static string? watchNext(NativeWatch source)
    {
        lock (source.Gate)
        {
            if (source.Closed) return null;
            if (source.Error is not null) throw source.Error;
            if (!source.Events.TryDequeue(out var item)) return null;
            source.Last = item.Name;
            return item.Kind;
        }
    }
    public static string watchName(NativeWatch source)
    { lock (source.Gate) { string result = source.Last; source.Last = ""; return result; } }
    public static Task watchReady(NativeWatch source)
    {
        lock (source.Gate)
        {
            if (source.Closed || source.Events.Count != 0 || source.Error is not null) return Task.CompletedTask;
            source.Waiter ??= new(TaskCreationOptions.RunContinuationsAsynchronously);
            return source.Waiter.Task;
        }
    }
    public static bool watchClosed(NativeWatch source) { lock (source.Gate) return source.Closed; }
    public static void watchClose(NativeWatch source)
    {
        TaskCompletionSource? waiter;
        lock (source.Gate) { if (source.Closed) return; source.Closed = true; waiter = source.Waiter; source.Waiter = null; }
        source.Cleanup.Unregister();
        foreach (var watcher in source.Sources) watcher.Dispose();
        waiter?.TrySetResult();
    }
}
