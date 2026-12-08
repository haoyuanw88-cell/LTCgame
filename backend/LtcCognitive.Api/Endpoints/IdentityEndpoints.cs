using LtcCognitive.Api.Contracts;
using LtcCognitive.Api.Services;

namespace LtcCognitive.Api.Endpoints;

public static class IdentityEndpoints
{
    public static IEndpointRouteBuilder MapIdentityEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v2/auth").WithTags("Identity").RequireRateLimiting("authentication");
        group.MapPost("/guest", async (GuestSignInRequest request, IIdentityService identity, CancellationToken ct) =>
        {
            try
            {
                var session = await identity.SignInGuestAsync(request, ct);
                // Unity 使用六位數的公開玩家 ID，資料庫與 Token 繼續使用整數主鍵。
                return Results.Ok(new
                {
                    playerId = FormattableString.Invariant($"P{session.PlayerId:D6}"),
                    session.PlayerCode,
                    session.DisplayName,
                    session.AccessToken,
                    session.ExpiresAtUtc,
                    session.IsNewPlayer
                });
            }
            catch (ArgumentException exception)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["installationUid"] = [exception.Message] });
            }
        });
        group.MapGet("/me", async (HttpRequest request, IIdentityService identity, CancellationToken ct) =>
        {
            var player = await identity.AuthenticateAsync(request.Headers.Authorization, ct);
            return player is null ? Results.Unauthorized() : Results.Ok(player);
        });
        group.MapPost("/logout", async (HttpRequest request, IIdentityService identity, CancellationToken ct) =>
            await identity.RevokeAsync(request.Headers.Authorization, ct) ? Results.NoContent() : Results.Unauthorized());
        return app;
    }
}
