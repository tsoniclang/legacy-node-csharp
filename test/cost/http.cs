// Microsoft.NET.Sdk.Web
using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

static class HttpHand
{
    public static async Task Main()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        await using var app = builder.Build();
        app.Urls.Add("http://127.0.0.1:0");
        app.Run(async context =>
        {
            var path = context.Request.Path;
            if (path == "/stop")
            {
                await context.Response.WriteAsync("ok");
                app.Lifetime.StopApplication();
                return;
            }
            int size = path == "/small" ? 32 : path == "/large" ? 8388608 : throw new ArgumentException();
            byte[] bytes = new byte[size];
            Array.Fill(bytes, (byte)65);
            context.Response.ContentLength = size;
            await context.Response.Body.WriteAsync(bytes);
        });
        await app.StartAsync();
        Console.WriteLine(new Uri(app.Urls.Single()).Port);
        await app.WaitForShutdownAsync();
    }
}
