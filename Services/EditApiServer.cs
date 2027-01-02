/* MIT License · Copyright (c) 2026 Elena Me · SiaGlobe (SiaPLC) · Source: https://siaplc.ru · MANIFEST-CODE-MIT */
using System;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Avalonia.Threading;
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
            ProgramLog.Write($"API: слушаю http://127.0.0.1:{_port}/");
            _ = Task.Run(ApiLoop);
        }
        catch (Exception ex)
        {
            ProgramLog.WriteCrash($"API: не удалось запустить http://127.0.0.1:{_port}/", ex);
        }
    }

    public void Stop()
    {
        try { _http?.Stop(); } catch (Exception ex) { ProgramLog.WriteCrash("API: остановка слушателя", ex); }
        _http = null;
    }

    private async Task ApiLoop()
    {
        while (_http is { IsListening: true })
        {
            HttpListenerContext ctx;
            try { ctx = await _http.GetContextAsync(); }
            catch (Exception ex)
            {
                if (_http is { IsListening: true }) ProgramLog.WriteCrash("API: ожидание HTTP-запроса", ex);
                break;
            }

            var method = "?";
            var path = "/";
            var target = "/";
            try
            {
                method = ctx.Request.HttpMethod ?? "?";
                path = ctx.Request.Url?.AbsolutePath ?? "/";
                target = ctx.Request.Url?.PathAndQuery ?? path;
                var query = ctx.Request.Url?.Query ?? "";
                string body;
                var code = 200;
                if (path != "/api/state" && path != "/api/version")
                    ProgramLog.Write($"API→ {method} {target}");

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
                        var hasFile = !string.IsNullOrWhiteSpace(file);
                        var opened = true;
                        // Не отвечаем второй копии, пока UI-поток действительно не
                        // показал окно и не открыл файл. Иначе процесс-инициатор
                        // завершается раньше, чем просьба выполнена.
                        await Dispatcher.UIThread.InvokeAsync(() =>
                        {
                            _vm.ShowWindowRequested?.Invoke();
                            if (hasFile)
                            {
                                _vm.OpenPath(file!);
                                opened = _vm.LastOpenSucceeded;
                            }
                        });
                        if (hasFile)
                        {
                            body = new JsonObject { ["ok"] = opened, ["opened"] = opened }.ToJsonString();
                            if (!opened) code = 422;
                        }
                        else body = "{\"ok\":true}";
                        break;
                    }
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
                        // HTTP-запрос приходит в фоновом потоке: показ окна и
                        // MainWindow-состояние можно менять только в UI-потоке.
                        // Ждём выполнения, чтобы ok означал уже показанное окно.
                        await Dispatcher.UIThread.InvokeAsync(() => _vm.ShowWindowRequested?.Invoke());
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
                ProgramLog.Write($"API← {method} {path}: {code}, {bytes.Length} байт");
            }
            catch (Exception ex)
            {
                ProgramLog.WriteCrash($"API {method} {target}", ex);
                try { ctx.Response.Abort(); } catch { }
            }
        }
    }
}
