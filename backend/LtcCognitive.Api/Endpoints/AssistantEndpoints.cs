using LtcCognitive.Api.Services;
using Microsoft.AspNetCore.Mvc;
using System.Text.Json;

namespace LtcCognitive.Api.Endpoints;

public static class AssistantEndpoints
{
    const int MaxImageBytes = 2 * 1024 * 1024;
    const int MaxAudioBytes = 1024 * 1024;
    const int MaxBase64Length = ((MaxImageBytes + 2) / 3) * 4;

    public sealed record VisionRequest(string? SchemaVersion, string? ImageMediaType, string? ImageBase64, string? Question);

    public static IEndpointRouteBuilder MapAssistantEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/v1/assistant/analyze", AnalyzeAsync)
            .WithTags("Assistant")
            .WithMetadata(new RequestSizeLimitAttribute(MaxBase64Length + 4096))
            .RequireRateLimiting("assistant-vision");
        app.MapPost("/api/v1/assistant/transcribe", TranscribeAsync)
            .WithTags("Assistant")
            .WithMetadata(new RequestSizeLimitAttribute(MaxAudioBytes))
            .RequireRateLimiting("assistant-vision");
        app.MapPost("/api/v1/assistant/transcribe/taigi", TranscribeTaigiAsync)
            .WithTags("Assistant")
            .WithMetadata(new RequestSizeLimitAttribute(MaxAudioBytes))
            .RequireRateLimiting("assistant-vision");
        return app;
    }

    static Task<IResult> TranscribeAsync(HttpRequest request, IIdentityService identity,
        OpenAiVisionService vision, CancellationToken ct) => ReadTranscriptionAsync(request, identity, vision, false, ct);

    static Task<IResult> TranscribeTaigiAsync(HttpRequest request, IIdentityService identity,
        OpenAiVisionService vision, CancellationToken ct) => ReadTranscriptionAsync(request, identity, vision, true, ct);

    static async Task<IResult> ReadTranscriptionAsync(HttpRequest request, IIdentityService identity,
        OpenAiVisionService vision, bool useTaigi, CancellationToken ct)
    {
        if (await identity.AuthenticateAsync(request.Headers.Authorization, ct) is null)
            return Error(401, "請先登入玩家帳號，再使用語音輸入。");
        if (!string.Equals(request.ContentType, "audio/wav", StringComparison.OrdinalIgnoreCase))
            return Error(415, "語音資料必須是 WAV。");
        if (request.ContentLength is null or <= 44 or > MaxAudioBytes)
            return Error(400, "錄音空白或超過大小限制。");
        var wav = new byte[(int)request.ContentLength.Value];
        try { await request.Body.ReadExactlyAsync(wav, ct); }
        catch (IOException) { return Error(400, "錄音資料不完整。"); }
        if (!wav.AsSpan(0, 4).SequenceEqual("RIFF"u8) || !wav.AsSpan(8, 4).SequenceEqual("WAVE"u8))
            return Error(400, "無法讀取 WAV 錄音。");
        try { return Results.Ok(new { transcript = await vision.TranscribeAsync(wav, useTaigi, ct) }); }
        catch (VisionAnalysisException e) { return Error(e.StatusCode, e.Message); }
    }

    static async Task<IResult> AnalyzeAsync(HttpRequest request, IIdentityService identity,
        OpenAiVisionService vision, CancellationToken ct)
    {
        if (await identity.AuthenticateAsync(request.Headers.Authorization, ct) is null)
            return Error(401, "請先登入玩家帳號，再使用畫面分析。");

        if (!vision.IsConfigured)
            return Error(503, "後端尚未設定 Gemini 或 OpenAI 的 API 金鑰。");

        if (request.ContentLength > MaxBase64Length + 4096)
            return Error(413, "畫面資料超過大小限制。");

        if (!request.HasJsonContentType())
            return Error(415, "請使用 application/json。");

        VisionRequest? body;
        try { body = await request.ReadFromJsonAsync<VisionRequest>(ct); }
        catch (BadHttpRequestException e) when (e.StatusCode == 413)
        {
            return Error(413, "畫面資料超過大小限制。");
        }
        catch (JsonException) { return Error(400, "畫面分析請求格式錯誤。"); }

        if (body?.SchemaVersion != "1.0" || body.ImageMediaType != "image/jpeg" ||
            string.IsNullOrEmpty(body.ImageBase64))
            return Error(400, "需要 1.0 版請求與 JPEG 畫面。");

        if (body.ImageBase64.Length > MaxBase64Length)
            return Error(413, "畫面資料超過大小限制。");
        if (body.Question?.Length > 400)
            return Error(400, "問題最多 400 字。");

        var jpeg = new byte[body.ImageBase64.Length / 4 * 3];
        if (!Convert.TryFromBase64String(body.ImageBase64, jpeg, out int length) ||
            length > MaxImageBytes || !HasSupportedJpegDimensions(jpeg.AsSpan(0, length)))
            return Error(400, "畫面必須是有效的 JPEG，且長寬各不超過 2048 像素。");

        try
        {
            var result = await vision.AnalyzeAsync(Convert.ToBase64String(jpeg, 0, length), body.Question?.Trim(), ct);
            return Results.Ok(new { success = true, analysis = result, error = "" });
        }
        catch (VisionAnalysisException e) { return Error(e.StatusCode, e.Message); }
    }

    static IResult Error(int status, string error) =>
        Results.Json(new { success = false, analysis = (object?)null, error }, statusCode: status);

    // 讀取 JPEG 的 SOF 標頭限制尺寸。完整圖片解碼由模型服務處理。
    static bool HasSupportedJpegDimensions(ReadOnlySpan<byte> jpeg)
    {
        if (jpeg.Length < 4 || jpeg[0] != 0xff || jpeg[1] != 0xd8 ||
            jpeg[^2] != 0xff || jpeg[^1] != 0xd9) return false;
        int offset = 2;
        while (offset < jpeg.Length)
        {
            if (jpeg[offset++] != 0xff) return false;
            while (offset < jpeg.Length && jpeg[offset] == 0xff) offset++;
            if (offset >= jpeg.Length - 2) return false;
            byte marker = jpeg[offset++];
            if (marker is 0xda or 0xd9) return false;
            int size = (jpeg[offset] << 8) | jpeg[offset + 1];
            if (size < 2 || size > jpeg.Length - offset) return false;
            if (marker is 0xc0 or 0xc1 or 0xc2)
            {
                if (size < 8) return false;
                int height = (jpeg[offset + 3] << 8) | jpeg[offset + 4];
                int width = (jpeg[offset + 5] << 8) | jpeg[offset + 6];
                return height is > 0 and <= 2048 && width is > 0 and <= 2048;
            }
            offset += size;
        }
        return false;
    }
}
