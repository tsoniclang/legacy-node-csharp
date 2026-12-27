namespace tsonic.node_csharp;
#nullable enable
using System.Threading.Tasks;

public static class @fs_promises
{
    public static Task<long[]> statNumbersTask(string path, bool follow) => Task.Run(() => @fs.statNumbers(path, follow));
    public static Task<long[]?> statOptionalTask(string path, bool follow, bool required) => Task.Run(() => @fs.statOptional(path, follow, required));
    public static Task<byte[]> readBytesTask(string path) => Task.Run(() => @fs.readBytes(path));
    public static Task<string> readTextTask(string path, string encoding) => Task.Run(() => @fs.readText(path, encoding));
    public static Task writeBytesTask(string path, byte[] data, bool append) => Task.Run(() => @fs.writeBytes(path, data, append));
    public static Task writeTextTask(string path, string data, bool append) => Task.Run(() => @fs.writeText(path, data, append));
    public static Task cpNative(string from, string to, @fs_copy.CopyPolicy policy) => Task.Run(() => @fs.cpNative(from, to, policy));
    public static Task copyContentsTask(string source, string target) => Task.Run(() => @fs.copyContents(source, target));
    public static Task<string?> makeFolderTask(string path, bool parents) => Task.Run(() => @fs.makeFolder(path, parents));
    public static Task<string> makeTemporaryTask(string prefix) => Task.Run(() => @fs.makeTemporary(prefix));
    public static Task<string[]> listFolderTask(string path) => Task.Run(() => @fs.listFolder(path));
    public static Task renameEntryTask(string source, string target) => Task.Run(() => @fs.renameEntry(source, target));
    public static Task makeLinkTask(string target, string path) => Task.Run(() => @fs.makeLink(target, path));
    public static Task removeFileTask(string path) => Task.Run(() => @fs.removeFile(path));
    public static Task removeEntryTask(string path, bool force, bool recursive) => Task.Run(() => @fs.removeEntry(path, force, recursive));
    public static Task accessPathTask(string path, uint mode) => Task.Run(() => @fs.accessPath(path, mode));
    public static Task changeModeTask(string path, uint mode) => Task.Run(() => @fs.changeMode(path, mode));
    public static Task changeOwnerTask(string path, int uid, int gid, bool follow) => Task.Run(() => @fs.changeOwner(path, uid, gid, follow));
    public static Task changeTimesTask(string path, double atime, double mtime, bool follow) => Task.Run(() => @fs.changeTimes(path, atime, mtime, follow));
    public static Task makeHardLinkTask(string path, string destination) => Task.Run(() => @fs.makeHardLink(path, destination));
    public static Task<string> readLinkTask(string path) => Task.Run(() => @fs.readLink(path));
    public static Task removeFolderTask(string path) => Task.Run(() => @fs.removeFolder(path));
    public static Task truncateFileTask(string path, long length) => Task.Run(() => @fs.truncateFile(path, length));
    public static Task<long[]> fileSystemNumbersTask(string path) => Task.Run(() => @fs.fileSystemNumbers(path));
    public static Task<fs_directory.DirectoryPage> directoryTask(string path) =>
        Task.Run(() => fs.directoryPage(path));
}
