using Newtonsoft.Json;

using Puniemu.Src.Server.GameServer.DataClasses;

namespace Puniemu.Src.Server.GameServer.Requests.DefaultHandler.Logic
{
    public class DefaultHandler
    {
        public static async Task HandleAsync(HttpContext ctx)
        {
            try
            {
                var path = ctx.Request.Path;
                // WebView pages (/web/viewpage.nhn, noticeBannerPage, ...)
                // expect HTML; returning encrypted JSON garbage can crash
                // the in-game WebView. Serve a minimal page instead.
                if (HttpMethods.IsGet(ctx.Request.Method) &&
                    (path.StartsWithSegments("/web") || path.Value!.EndsWith(".html")))
                {
                    ctx.Response.ContentType = "text/html; charset=utf-8";
                    await ctx.Response.WriteAsync("<!DOCTYPE html><html><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1\"></head><body></body></html>");
                    return;
                }
                if (path.Value!.EndsWith("favicon.ico"))
                {
                    ctx.Response.StatusCode = StatusCodes.Status204NoContent;
                    return;
                }
                Console.WriteLine($"unimplemented request (success shape returned): {path}");
                // Success shape, not an error dialog: unknown endpoints must
                // not surface as rc/communication errors in the client.
                var res = new CommonResponse { ResultCode = 0, NextScreenType = 0, ResultType = 0 };
                var msgJson = JsonConvert.SerializeObject(await res.ToDictionary());
                var encrypted = NHNCrypt.Logic.NHNCrypt.EncryptResponse(msgJson);
                ctx.Response.Headers.ContentType = "application/json";
                await ctx.Response.WriteAsync(encrypted);
            }
            catch
            {
                ctx.Response.StatusCode = StatusCodes.Status500InternalServerError;
                await ctx.Response.WriteAsync("Internal server error");
            }
        }
    }
}
