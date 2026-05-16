namespace MixPay.Payments.Api.Auth;

public record TokenRequest(string ApiKey);
public record TokenResponse(string AccessToken, string TokenType, int ExpiresIn, Guid ClientId, string[] Scopes);

public static class MixPayClaims
{
    public const string ClientId = "mixpay:client_id";
    public const string Scopes = "mixpay:scopes";
}
