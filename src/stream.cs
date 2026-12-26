namespace tsonic.node_csharp;
using System;

public static class @stream
{
    [ThreadStatic] private static bool initialized;
    [ThreadStatic] private static uint byteMark;
    [ThreadStatic] private static uint objectMark;

    private static void Initialize()
    {
        if (initialized) return;
        byteMark = 65536;
        objectMark = 16;
        initialized = true;
    }

    public static uint hostGetDefaultHighWaterMark(bool objectMode)
    {
        Initialize();
        return objectMode ? objectMark : byteMark;
    }

    public static void hostSetDefaultHighWaterMark(bool objectMode, uint value)
    {
        Initialize();
        if (objectMode) objectMark = value;
        else byteMark = value;
    }
}
