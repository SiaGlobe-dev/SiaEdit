/* MIT License · Copyright (c) 2026 Elena Me · SiaGlobe (SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using SiaEdit.ViewModels;

namespace SiaEdit.Services;

/// <summary>Локальный HTTP/JSON API SiaEdit; вся прикладная логика — в MainViewModel.</summary>
public sealed class EditApiServer
{
    private readonly MainViewModel _vm;
    private readonly int _port;
    private HttpListener? _http;

    public EditApiServer(MainViewModel vm, int port)
    {
        _vm = vm;
        _port = port;
    }

    public void Start()
    {
        try
        {
            _http = new HttpListener();
            _http.Prefixes.Add($"http://127.0.0.1:{_port}/");
            _http.Start();
            _ = Task.Run(ApiLoop);
        }
        catch { }
    }

    public void Stop()
    {
        try { _http?.Stop(); } catch { }
        _http = null;
    }

    private async Task ApiLoop()
    {
        while (_http is { IsListening: true })
        {
            HttpListenerContext ctx;
            try { ctx = await _http.GetContextAsync(); }
            catch { break; }

            try
            {
                var path = ctx.Request.Url?.AbsolutePath ?? "/";
                var query = ctx.Request.Url?.Query ?? "";
                string body;
                var code = 200;

                switch (path)
                {
                    case "/api/state":
                        body = _vm.BuildApiState().ToJsonString();
                        break;
                    case "/api/version":
                        body = new JsonObject { ["program"] = "SiaEdit", ["version"] = _vm.Version, ["mode"] = _vm.Mode }.ToJsonString();
                        break;
                    case "/api/screenshot":
                    {
                        var outPath = System.Web.HttpUtility.ParseQueryString(query).Get("path");
                        if (string.IsNullOrWhiteSpace(outPath)) { body = "{\"ok\":false,\"error\":\"path required\"}"; code = 400; break; }
                        body = (_vm.ScreenshotProvider?.Invoke(outPath!) ?? new JsonObject { ["ok"] = false, ["error"] = "screenshot unavailable" }).ToJsonString();
                        break;
                    }
                    case "/api/open":
                    {
                        var file = System.Web.HttpUtility.ParseQueryString(query).Get("path");
                        if (!string.IsNullOrWhiteSpace(file)) _vm.OpenFromApi(file!);
                        body = "{\"ok\":true}";
                        break;
                    }
                    case "/api/assoc/set":
                    {
                        var ext = System.Web.HttpUtility.ParseQueryString(query).Get("ext") ?? "";
                        var on = System.Web.HttpUtility.ParseQueryString(query).Get("on") != "0";
                        body = _vm.SetAssociationFromApi(ext, on).ToJsonString();
                        break;
                    }
                    case "/api/associations/apply":
                        body = _vm.ApplyAssociationsFromApi().ToJsonString();
                        break;
                    case "/api/convert":
                    {
                        var enc = System.Web.HttpUtility.ParseQueryString(query).Get("enc") ?? DocumentService.Utf8;
                        body = _vm.ConvertFromApi(enc).ToJsonString();
                        break;
                    }
                    case "/api/associations":
                        _vm.OpenAssociationsFromApi();
                        body = "{\"ok\":true}";
                        break;
                    case "/api/window":
                        _vm.ShowWindowRequested?.Invoke();
                        body = "{\"ok\":true}";
                        break;
                    case "/api/language":
                    {
                        var lang = System.Web.HttpUtility.ParseQueryString(query).Get("lang") ?? "";
                        body = _vm.SetLanguageFromApi(lang).ToJsonString();
                        break;
                    }
                    case "/api/theme":
                    {
                        var theme = System.Web.HttpUtility.ParseQueryString(query).Get("id") ?? "";
                        body = _vm.SetThemeFromApi(theme).ToJsonString();
                        break;
                    }
                    default:
                        body = new JsonObject { ["ok"] = false, ["error"] = Localizer.Instance["api.unknown_method"] }.ToJsonString();
                        code = 404;
                        break;
                }

                var bytes = Encoding.UTF8.GetBytes(body);
                ctx.Response.StatusCode = code;
                ctx.Response.ContentType = "application/json; charset=utf-8";
                await ctx.Response.OutputStream.WriteAsync(bytes, 0, bytes.Length);
                ctx.Response.Close();
            }
            catch { try { ctx.Response.Abort(); } catch { } }
        }
    }
}
