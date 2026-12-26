namespace tsonic.node_csharp;
using System;
using System.ComponentModel;
using System.IO;
using System.Net.Sockets;

internal static class HostError
{
    // Ordered as in os.constants.errno. The first alias supplies the error prefix.
    private static bool Mac => OperatingSystem.IsMacOS();
    internal static readonly (string Name, int Code)[] Numbers =
    [
        ("E2BIG", 7),
        ("EACCES", 13),
        ("EADDRINUSE", Mac ? 48 : 98),
        ("EADDRNOTAVAIL", Mac ? 49 : 99),
        ("EAFNOSUPPORT", Mac ? 47 : 97),
        ("EAGAIN", Mac ? 35 : 11),
        ("EALREADY", Mac ? 37 : 114),
        ("EBADF", 9),
        ("EBADMSG", Mac ? 94 : 74),
        ("EBUSY", 16),
        ("ECANCELED", Mac ? 89 : 125),
        ("ECHILD", 10),
        ("ECONNABORTED", Mac ? 53 : 103),
        ("ECONNREFUSED", Mac ? 61 : 111),
        ("ECONNRESET", Mac ? 54 : 104),
        ("EDEADLK", Mac ? 11 : 35),
        ("EDESTADDRREQ", Mac ? 39 : 89),
        ("EDOM", 33),
        ("EDQUOT", Mac ? 69 : 122),
        ("EEXIST", 17),
        ("EFAULT", 14),
        ("EFBIG", 27),
        ("EHOSTUNREACH", Mac ? 65 : 113),
        ("EIDRM", Mac ? 90 : 43),
        ("EILSEQ", Mac ? 92 : 84),
        ("EINPROGRESS", Mac ? 36 : 115),
        ("EINTR", 4),
        ("EINVAL", 22),
        ("EIO", 5),
        ("EISCONN", Mac ? 56 : 106),
        ("EISDIR", 21),
        ("ELOOP", Mac ? 62 : 40),
        ("EMFILE", 24),
        ("EMLINK", 31),
        ("EMSGSIZE", Mac ? 40 : 90),
        ("EMULTIHOP", Mac ? 95 : 72),
        ("ENAMETOOLONG", Mac ? 63 : 36),
        ("ENETDOWN", Mac ? 50 : 100),
        ("ENETRESET", Mac ? 52 : 102),
        ("ENETUNREACH", Mac ? 51 : 101),
        ("ENFILE", 23),
        ("ENOBUFS", Mac ? 55 : 105),
        ("ENODATA", Mac ? 96 : 61),
        ("ENODEV", 19),
        ("ENOENT", 2),
        ("ENOEXEC", 8),
        ("ENOLCK", Mac ? 77 : 37),
        ("ENOLINK", Mac ? 97 : 67),
        ("ENOMEM", 12),
        ("ENOMSG", Mac ? 91 : 42),
        ("ENOPROTOOPT", Mac ? 42 : 92),
        ("ENOSPC", 28),
        ("ENOSR", Mac ? 98 : 63),
        ("ENOSTR", Mac ? 99 : 60),
        ("ENOSYS", Mac ? 78 : 38),
        ("ENOTCONN", Mac ? 57 : 107),
        ("ENOTDIR", 20),
        ("ENOTEMPTY", Mac ? 66 : 39),
        ("ENOTSOCK", Mac ? 38 : 88),
        ("ENOTSUP", Mac ? 45 : 95),
        ("ENOTTY", 25),
        ("ENXIO", 6),
        ("EOPNOTSUPP", Mac ? 102 : 95),
        ("EOVERFLOW", Mac ? 84 : 75),
        ("EPERM", 1),
        ("EPIPE", 32),
        ("EPROTO", Mac ? 100 : 71),
        ("EPROTONOSUPPORT", Mac ? 43 : 93),
        ("EPROTOTYPE", Mac ? 41 : 91),
        ("ERANGE", 34),
        ("EROFS", 30),
        ("ESPIPE", 29),
        ("ESRCH", 3),
        ("ESTALE", Mac ? 70 : 116),
        ("ETIME", Mac ? 101 : 62),
        ("ETIMEDOUT", Mac ? 60 : 110),
        ("ETXTBSY", 26),
        ("EWOULDBLOCK", Mac ? 35 : 11),
        ("EXDEV", 18),
    ];

    internal static string Name(int code)
    {
        foreach (var entry in Numbers)
            if (entry.Code == code) return entry.Name;
        return "E" + code;
    }

    internal static IOException Failure(int code, string call) =>
        new($"{Name(code)}: {new Win32Exception(code).Message}, {call}", code);

    internal static IOException Socket(SocketException error) => Failure(error.NativeErrorCode, "socket");
}
