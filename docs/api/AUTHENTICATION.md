# Authentication API

All routes use the `/api/v1/auth` prefix and the standard Bookia API response envelope.

| Method and route | Purpose | Access token |
| --- | --- | --- |
| `POST /register` | Create a Customer account and issue access/refresh tokens | No |
| `POST /login` | Authenticate by email and password | No |
| `POST /refresh` | Rotate a refresh token | No |
| `POST /logout` | Revoke the supplied refresh-token session | Yes |
| `POST /logout-all` | Revoke all refresh-token sessions for the current user | Yes |
| `POST /forgot-password` | Request a six-digit OTP | No |
| `POST /verify-otp` | Verify an OTP and receive a reset-session token | No |
| `POST /reset-password` | Set a new password with a reset-session token | No |
| `POST /google` and `POST /apple` | Sign in or create an account using a provider identity token | No |
| `POST /google/link` and `POST /apple/link` | Link a provider identity to the authenticated account | Yes |

## Token behavior

Access tokens are short-lived JWTs. Refresh tokens are opaque, returned once, and stored as SHA-256 hashes. Refreshing rotates the token; presenting a replaced token revokes all active tokens in its token family. Password reset and logout revoke refresh sessions. Already-issued access JWTs remain valid until their short expiry.

Do not store access, refresh, OTP, or reset-session tokens in logs or source control. Store client refresh tokens in platform-secure storage.

## Password reset and email

Forgot-password responses are the same whether or not an account exists. OTPs expire after five minutes by default, have a configurable attempt limit and resend cooldown, and are stored only as keyed hashes. Verification returns a short-lived, single-use reset-session token.

Development defaults to the in-memory `Outbox` email provider. It does not expose messages over HTTP or log OTPs. For a manually testable local email flow, run an SMTP test server such as Mailpit and configure:

```text
Email__Provider=Smtp
Email__SmtpHost=localhost
Email__SmtpPort=1025
Email__UseSsl=false
```

Production must use a real SMTP provider or another secure `IEmailSender` implementation and secret-managed credentials.

## Google and Apple setup

Set `Authentication__Google__ClientId` and `Authentication__Apple__ClientId` to the exact audience values expected in the provider identity tokens. The API validates the signature against provider JWKS and checks issuer, audience, expiry, and nonce. The API does not accept a client-supplied email or user ID as proof of identity.

Send the nonce value that the API is expected to compare with the identity token's `nonce` claim. If a provider SDK hashes a raw nonce before placing it in the token, send the matching claim value.

Existing accounts are not automatically merged based on matching email addresses. The user must authenticate to the existing Bookia account and call the matching `/google/link` or `/apple/link` route with a provider identity token.

Real provider sign-in requires valid client IDs and provider-issued tokens; the integration tests use a validator mock and do not claim live-provider verification.

## Rate limits

Default limits are 8 requests per minute for authentication routes, 3 requests per minute for OTP and password-reset routes, and 120 requests per minute globally. These values are configurable under `RateLimiting` in application settings.
