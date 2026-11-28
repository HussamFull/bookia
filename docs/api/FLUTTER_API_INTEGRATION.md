# Flutter API integration guide

This guide describes the implemented Bookia v1 REST contract for the Flutter client. The backend is an API-only ASP.NET Core service; use Dio or another HTTP client rather than browser-only assumptions.

## Environments and verified URLs

| Target | Base URL | Status |
|---|---|---|
| Local development on this host | `http://localhost:5156` | Verified in Phase 10 |
| Android emulator reaching the host machine | `http://10.0.2.2:5156` | Device-specific address; verify from the emulator |
| iOS simulator | `http://localhost:5156` | Device-specific address; verify from the simulator |
| Physical device | `http://<developer-machine-LAN-IP>:5156` | Pending device/network verification |
| Development deployment | Not assigned | Pending deployment; see the Postman environment placeholder |

`GET /scalar` redirects to the Scalar explorer and was verified locally. `GET /openapi/v1.json`, `GET /health/live`, and `GET /health/ready` were also verified locally. HTTPS on the local launch profile and any remote host remain unverified. Do not ship an HTTP development URL in a production build.

## Common contract

JSON API responses use the `ApiResponse<T>` envelope:

```json
{
  "success": true,
  "message": "Request completed successfully.",
  "data": {},
  "errors": null,
  "traceId": "correlation-id"
}
```

For errors, `success` is `false`, `data` is `null`, and `errors` contains `{ "code", "property", "message" }` entries. Use both the HTTP status and `success`; do not treat an HTTP 200 response with `success: false` as success. The protected digital-library download and public book-image endpoint return file bytes rather than the JSON envelope.

| Header | When to send |
|---|---|
| `Accept: application/json` | All JSON API requests |
| `Authorization: Bearer <accessToken>` | All authenticated customer and admin operations |
| `Accept-Language: en-US` or `ar` | Localized catalog, home, content, support, cart, checkout, wishlist, and library reads. The API currently resolves to `en` or `ar`; default is `en`. |
| `X-Currency: EUR` | Home/catalog pricing, wishlist, cart, and checkout when requesting a currency other than the configured default |
| `Idempotency-Key: <stable-unique-key>` | Place order, initiate payment, and refund. Reuse the same key when retrying the same logical operation. |
| `X-Bookia-Signature` | Payment-provider webhook only; generated and verified by the provider integration, never by the Flutter app |
| `Content-Type: application/json` | JSON request bodies; use `multipart/form-data` for avatar and admin asset uploads |

## Complete route and DTO matrix

The route matrix is generated from the runtime OpenAPI v1 document. `—` means the operation has no JSON request body or a file/binary response. `Bearer` means an access token is required. Admin operations require `Admin` or `SuperAdmin`; role assignment is restricted to `SuperAdmin`.

| Method | Route / query parameters | Auth / permission | Headers | Request DTO | Success response DTO |
|---|---|---|---|---|---|
| `GET` | `/api/v1/addresses` | Bearer | `Accept, Authorization` | `—` | `ApiResponseOfIReadOnlyListOfUserAddressResponse` |
| `POST` | `/api/v1/addresses` | Bearer | `Accept, Authorization, Content-Type` | `UserAddressRequest` | `ApiResponseOfUserAddressResponse` |
| `PUT` | `/api/v1/addresses/{addressId}` | Bearer | `Accept, Authorization, Content-Type` | `UserAddressRequest` | `ApiResponseOfUserAddressResponse` |
| `DELETE` | `/api/v1/addresses/{addressId}` | Bearer | `Accept, Authorization` | `—` | `ApiResponseOfObject` |
| `PUT` | `/api/v1/addresses/{addressId}/default` | Bearer | `Accept, Authorization, Content-Type` | `—` | `ApiResponseOfUserAddressResponse` |
| `GET` | `/api/v1/admin/audit-logs?page, pageSize, actorUserId, action, entityType` | Admin/SuperAdmin | `Accept, Authorization` | `—` | `ApiResponseOfPagedResultOfAdminAuditLogResponse` |
| `GET` | `/api/v1/admin/authors?page, pageSize` | Admin/SuperAdmin | `Accept, Authorization` | `—` | `ApiResponseOfPagedResultOfAdminAuthorResponse` |
| `POST` | `/api/v1/admin/authors` | Admin/SuperAdmin | `Accept, Authorization, Content-Type` | `AdminAuthorRequest` | `ApiResponseOfAdminEntityResponse` |
| `PUT` | `/api/v1/admin/authors/{id}` | Admin/SuperAdmin | `Accept, Authorization, Content-Type` | `AdminAuthorRequest` | `ApiResponseOfAdminEntityResponse` |
| `DELETE` | `/api/v1/admin/authors/{id}` | Admin/SuperAdmin | `Accept, Authorization` | `—` | `ApiResponseOfObject` |
| `GET` | `/api/v1/admin/banners?page, pageSize` | Admin/SuperAdmin | `Accept, Authorization` | `—` | `ApiResponseOfPagedResultOfBanner` |
| `POST` | `/api/v1/admin/banners` | Admin/SuperAdmin | `Accept, Authorization, Content-Type` | `AdminBannerRequest` | `ApiResponseOfAdminEntityResponse` |
| `PUT` | `/api/v1/admin/banners/{id}` | Admin/SuperAdmin | `Accept, Authorization, Content-Type` | `AdminBannerRequest` | `ApiResponseOfObject` |
| `DELETE` | `/api/v1/admin/banners/{id}` | Admin/SuperAdmin | `Accept, Authorization` | `—` | `ApiResponseOfObject` |
| `GET` | `/api/v1/admin/books?page, pageSize` | Admin/SuperAdmin | `Accept, Authorization` | `—` | `ApiResponseOfPagedResultOfAdminBookListItem` |
| `POST` | `/api/v1/admin/books` | Admin/SuperAdmin | `Accept, Authorization, Content-Type` | `AdminBookRequest` | `ApiResponseOfAdminEntityResponse` |
| `POST` | `/api/v1/admin/books/{bookId}/images` | Admin/SuperAdmin | `Accept, Authorization, Content-Type` | `multipart/form-data (object)` | `ApiResponseOfAdminBookImageResponse` |
| `GET` | `/api/v1/admin/books/{bookId}/variants` | Admin/SuperAdmin | `Accept, Authorization` | `—` | `ApiResponseOfIReadOnlyListOfAdminBookVariantResponse` |
| `POST` | `/api/v1/admin/books/{bookId}/variants` | Admin/SuperAdmin | `Accept, Authorization, Content-Type` | `AdminBookVariantRequest` | `ApiResponseOfAdminEntityResponse` |
| `PUT` | `/api/v1/admin/books/{bookId}/variants/{variantId}` | Admin/SuperAdmin | `Accept, Authorization, Content-Type` | `AdminBookVariantRequest` | `ApiResponseOfObject` |
| `DELETE` | `/api/v1/admin/books/{bookId}/variants/{variantId}` | Admin/SuperAdmin | `Accept, Authorization` | `—` | `ApiResponseOfObject` |
| `GET` | `/api/v1/admin/books/{bookId}/variants/{variantId}/digital-assets` | Admin/SuperAdmin | `Accept, Authorization` | `—` | `ApiResponseOfIReadOnlyListOfAdminDigitalAssetResponse` |
| `POST` | `/api/v1/admin/books/{bookId}/variants/{variantId}/digital-assets` | Admin/SuperAdmin | `Accept, Authorization, Content-Type` | `multipart/form-data (object)` | `ApiResponseOfAdminDigitalAssetResponse` |
| `GET` | `/api/v1/admin/books/{bookId}/variants/{variantId}/prices` | Admin/SuperAdmin | `Accept, Authorization` | `—` | `ApiResponseOfIReadOnlyListOfAdminBookPriceResponse` |
| `PUT` | `/api/v1/admin/books/{bookId}/variants/{variantId}/prices/{currencyCode}` | Admin/SuperAdmin | `Accept, Authorization, Content-Type` | `AdminBookPriceRequest` | `ApiResponseOfAdminBookPriceResponse` |
| `DELETE` | `/api/v1/admin/books/{bookId}/variants/{variantId}/prices/{currencyCode}` | Admin/SuperAdmin | `Accept, Authorization` | `—` | `ApiResponseOfObject` |
| `GET` | `/api/v1/admin/books/{id}` | Admin/SuperAdmin | `Accept, Authorization` | `—` | `ApiResponseOfAdminBookDetailsResponse` |
| `PUT` | `/api/v1/admin/books/{id}` | Admin/SuperAdmin | `Accept, Authorization, Content-Type` | `AdminBookRequest` | `ApiResponseOfAdminEntityResponse` |
| `DELETE` | `/api/v1/admin/books/{id}` | Admin/SuperAdmin | `Accept, Authorization` | `—` | `ApiResponseOfObject` |
| `GET` | `/api/v1/admin/categories?page, pageSize` | Admin/SuperAdmin | `Accept, Authorization` | `—` | `ApiResponseOfPagedResultOfAdminCategoryListItem` |
| `POST` | `/api/v1/admin/categories` | Admin/SuperAdmin | `Accept, Authorization, Content-Type` | `AdminCategoryRequest` | `ApiResponseOfAdminEntityResponse` |
| `GET` | `/api/v1/admin/categories/{id}` | Admin/SuperAdmin | `Accept, Authorization` | `—` | `ApiResponseOfAdminCategoryResponse` |
| `PUT` | `/api/v1/admin/categories/{id}` | Admin/SuperAdmin | `Accept, Authorization, Content-Type` | `AdminCategoryRequest` | `ApiResponseOfAdminEntityResponse` |
| `DELETE` | `/api/v1/admin/categories/{id}` | Admin/SuperAdmin | `Accept, Authorization` | `—` | `ApiResponseOfObject` |
| `GET` | `/api/v1/admin/contact-messages?status, page, pageSize` | Admin/SuperAdmin | `Accept, Authorization` | `—` | `ApiResponseOfPagedResultOfAdminContactMessageResponse` |
| `PUT` | `/api/v1/admin/contact-messages/{id}` | Admin/SuperAdmin | `Accept, Authorization, Content-Type` | `AdminContactMessageUpdateRequest` | `ApiResponseOfObject` |
| `GET` | `/api/v1/admin/content-pages?page, pageSize` | Admin/SuperAdmin | `Accept, Authorization` | `—` | `ApiResponseOfPagedResultOfContentPage` |
| `POST` | `/api/v1/admin/content-pages` | Admin/SuperAdmin | `Accept, Authorization, Content-Type` | `AdminContentPageRequest` | `ApiResponseOfAdminEntityResponse` |
| `PUT` | `/api/v1/admin/content-pages/{id}` | Admin/SuperAdmin | `Accept, Authorization, Content-Type` | `AdminContentPageRequest` | `ApiResponseOfAdminEntityResponse` |
| `DELETE` | `/api/v1/admin/content-pages/{id}` | Admin/SuperAdmin | `Accept, Authorization` | `—` | `ApiResponseOfObject` |
| `GET` | `/api/v1/admin/coupons?page, pageSize` | Admin/SuperAdmin | `Accept, Authorization` | `—` | `ApiResponseOfPagedResultOfAdminCouponResponse` |
| `POST` | `/api/v1/admin/coupons` | Admin/SuperAdmin | `Accept, Authorization, Content-Type` | `AdminCouponRequest` | `ApiResponseOfAdminEntityResponse` |
| `PUT` | `/api/v1/admin/coupons/{id}` | Admin/SuperAdmin | `Accept, Authorization, Content-Type` | `AdminCouponRequest` | `ApiResponseOfAdminEntityResponse` |
| `DELETE` | `/api/v1/admin/coupons/{id}` | Admin/SuperAdmin | `Accept, Authorization` | `—` | `ApiResponseOfObject` |
| `GET` | `/api/v1/admin/dashboard/summary` | Admin/SuperAdmin | `Accept, Authorization` | `—` | `ApiResponseOfAdminDashboardSummary` |
| `PUT` | `/api/v1/admin/digital-assets/{assetId}/status` | Admin/SuperAdmin | `Accept, Authorization, Content-Type` | `AdminDigitalAssetStatusRequest` | `ApiResponseOfObject` |
| `GET` | `/api/v1/admin/exchange-rates?page, pageSize` | Admin/SuperAdmin | `Accept, Authorization` | `—` | `ApiResponseOfPagedResultOfExchangeRate` |
| `POST` | `/api/v1/admin/exchange-rates` | Admin/SuperAdmin | `Accept, Authorization, Content-Type` | `AdminExchangeRateRequest` | `ApiResponseOfAdminEntityResponse` |
| `PUT` | `/api/v1/admin/exchange-rates/{id}` | Admin/SuperAdmin | `Accept, Authorization, Content-Type` | `AdminExchangeRateRequest` | `ApiResponseOfObject` |
| `GET` | `/api/v1/admin/faqs?page, pageSize` | Admin/SuperAdmin | `Accept, Authorization` | `—` | `ApiResponseOfPagedResultOfFaq` |
| `POST` | `/api/v1/admin/faqs` | Admin/SuperAdmin | `Accept, Authorization, Content-Type` | `AdminFaqRequest` | `ApiResponseOfAdminEntityResponse` |
| `PUT` | `/api/v1/admin/faqs/{id}` | Admin/SuperAdmin | `Accept, Authorization, Content-Type` | `AdminFaqRequest` | `ApiResponseOfObject` |
| `DELETE` | `/api/v1/admin/faqs/{id}` | Admin/SuperAdmin | `Accept, Authorization` | `—` | `ApiResponseOfObject` |
| `POST` | `/api/v1/admin/inventory/adjust` | Admin/SuperAdmin | `Accept, Authorization, Content-Type` | `AdminInventoryAdjustmentRequest` | `ApiResponseOfAdminInventoryAdjustmentResponse` |
| `GET` | `/api/v1/admin/orders?page, pageSize, status` | Admin/SuperAdmin | `Accept, Authorization` | `—` | `ApiResponseOfPagedResultOfAdminOrderResponse` |
| `POST` | `/api/v1/admin/orders/{id}/shipments` | Admin/SuperAdmin | `Accept, Authorization, Content-Type` | `AdminCreateShipmentRequest` | `ApiResponseOfAdminShipmentResponse` |
| `PUT` | `/api/v1/admin/orders/{id}/status` | Admin/SuperAdmin | `Accept, Authorization, Content-Type` | `AdminUpdateOrderStatusRequest` | `ApiResponseOfAdminOrderResponse` |
| `POST` | `/api/v1/admin/payments/{paymentId}/refund` | Admin/SuperAdmin | `Accept, Authorization, Idempotency-Key, Content-Type` | `CreateRefundRequest` | `ApiResponseOfRefundResponse` |
| `GET` | `/api/v1/admin/publishers?page, pageSize` | Admin/SuperAdmin | `Accept, Authorization` | `—` | `ApiResponseOfPagedResultOfAdminPublisherResponse` |
| `POST` | `/api/v1/admin/publishers` | Admin/SuperAdmin | `Accept, Authorization, Content-Type` | `AdminPublisherRequest` | `ApiResponseOfAdminEntityResponse` |
| `PUT` | `/api/v1/admin/publishers/{id}` | Admin/SuperAdmin | `Accept, Authorization, Content-Type` | `AdminPublisherRequest` | `ApiResponseOfAdminEntityResponse` |
| `DELETE` | `/api/v1/admin/publishers/{id}` | Admin/SuperAdmin | `Accept, Authorization` | `—` | `ApiResponseOfObject` |
| `GET` | `/api/v1/admin/returns?status, page, pageSize` | Admin/SuperAdmin | `Accept, Authorization` | `—` | `ApiResponseOfPagedResultOfAdminReturnListItem` |
| `PUT` | `/api/v1/admin/returns/{returnId}/decision` | Admin/SuperAdmin | `Accept, Authorization, Content-Type` | `AdminReturnDecisionRequest` | `ApiResponseOfAdminReturnDecisionResponse` |
| `GET` | `/api/v1/admin/reviews?status, page, pageSize` | Admin/SuperAdmin | `Accept, Authorization` | `—` | `ApiResponseOfPagedResultOfAdminReviewResponse` |
| `PUT` | `/api/v1/admin/reviews/{id}/moderation` | Admin/SuperAdmin | `Accept, Authorization, Content-Type` | `AdminReviewModerationRequest` | `ApiResponseOfAdminReviewResponse` |
| `GET` | `/api/v1/admin/settings` | Admin/SuperAdmin | `Accept, Authorization` | `—` | `ApiResponseOfIReadOnlyListOfAppSetting` |
| `PUT` | `/api/v1/admin/settings/{key}` | Admin/SuperAdmin | `Accept, Authorization, Content-Type` | `AdminSettingUpdateRequest` | `ApiResponseOfObject` |
| `PUT` | `/api/v1/admin/shipments/{shipmentId}` | Admin/SuperAdmin | `Accept, Authorization, Content-Type` | `AdminUpdateShipmentRequest` | `ApiResponseOfAdminShipmentResponse` |
| `GET` | `/api/v1/admin/users?page, pageSize, search` | Admin/SuperAdmin | `Accept, Authorization` | `—` | `ApiResponseOfPagedResultOfAdminUserResponse` |
| `GET` | `/api/v1/admin/users/{id}` | Admin/SuperAdmin | `Accept, Authorization` | `—` | `ApiResponseOfAdminUserResponse` |
| `PUT` | `/api/v1/admin/users/{id}/roles` | SuperAdmin | `Accept, Authorization, Content-Type` | `AdminUpdateUserRolesRequest` | `ApiResponseOfAdminUserResponse` |
| `PUT` | `/api/v1/admin/users/{id}/status` | Admin/SuperAdmin | `Accept, Authorization, Content-Type` | `AdminUpdateUserStatusRequest` | `ApiResponseOfAdminUserResponse` |
| `POST` | `/api/v1/auth/apple` | Public | `Accept, Content-Type` | `ExternalLoginRequest` | `ApiResponseOfAuthResult` |
| `POST` | `/api/v1/auth/apple/link` | Bearer | `Accept, Authorization, Content-Type` | `ExternalLoginRequest` | `ApiResponseOfObject` |
| `POST` | `/api/v1/auth/forgot-password` | Public | `Accept, Content-Type` | `ForgotPasswordRequest` | `ApiResponseOfObject` |
| `POST` | `/api/v1/auth/google` | Public | `Accept, Content-Type` | `ExternalLoginRequest` | `ApiResponseOfAuthResult` |
| `POST` | `/api/v1/auth/google/link` | Bearer | `Accept, Authorization, Content-Type` | `ExternalLoginRequest` | `ApiResponseOfObject` |
| `POST` | `/api/v1/auth/login` | Public | `Accept, Content-Type` | `LoginRequest` | `ApiResponseOfAuthResult` |
| `POST` | `/api/v1/auth/logout` | Bearer | `Accept, Authorization, Content-Type` | `RefreshRequest` | `ApiResponseOfObject` |
| `POST` | `/api/v1/auth/logout-all` | Bearer | `Accept, Authorization, Content-Type` | `—` | `ApiResponseOfObject` |
| `POST` | `/api/v1/auth/refresh` | Public | `Accept, Content-Type` | `RefreshRequest` | `ApiResponseOfAuthResult` |
| `POST` | `/api/v1/auth/register` | Public | `Accept, Content-Type` | `RegisterRequest` | `ApiResponseOfAuthResult` |
| `POST` | `/api/v1/auth/reset-password` | Public | `Accept, Content-Type` | `ResetPasswordRequest` | `ApiResponseOfObject` |
| `POST` | `/api/v1/auth/verify-otp` | Public | `Accept, Content-Type` | `VerifyOtpRequest` | `ApiResponseOfResetSessionResult` |
| `GET` | `/api/v1/books?Search, CategoryId, AuthorId, PublisherId, Format, MinPrice, MaxPrice, InStock, Sort, Page, PageSize` | Public | `Accept, Accept-Language, X-Currency` | `—` | `ApiResponseOfBookPageResponse` |
| `GET` | `/api/v1/books/{bookId}/images/{imageId}` | Public | `Accept, Accept-Language, X-Currency` | `—` | `file/binary` |
| `GET` | `/api/v1/books/{bookId}/reviews?Page, PageSize` | Public | `Accept, Accept-Language, X-Currency` | `—` | `ApiResponseOfBookReviewsResponse` |
| `POST` | `/api/v1/books/{bookId}/reviews` | Bearer | `Accept, Authorization, Accept-Language, X-Currency, Content-Type` | `CreateReviewRequest` | `ApiResponseOfReviewResponse` |
| `GET` | `/api/v1/books/{idOrSlug}` | Public | `Accept, Accept-Language, X-Currency` | `—` | `ApiResponseOfBookDetailsResponse` |
| `GET` | `/api/v1/cart` | Bearer | `Accept, Authorization, Accept-Language, X-Currency` | `—` | `ApiResponseOfCartResponse` |
| `DELETE` | `/api/v1/cart` | Bearer | `Accept, Authorization, Accept-Language, X-Currency` | `—` | `ApiResponseOfCartResponse` |
| `POST` | `/api/v1/cart/apply-coupon` | Bearer | `Accept, Authorization, Accept-Language, X-Currency, Content-Type` | `ApplyCouponRequest` | `ApiResponseOfCartResponse` |
| `DELETE` | `/api/v1/cart/coupon` | Bearer | `Accept, Authorization, Accept-Language, X-Currency` | `—` | `ApiResponseOfCartResponse` |
| `POST` | `/api/v1/cart/items` | Bearer | `Accept, Authorization, Accept-Language, X-Currency, Content-Type` | `AddCartItemRequest` | `ApiResponseOfCartResponse` |
| `PUT` | `/api/v1/cart/items/{itemId}` | Bearer | `Accept, Authorization, Accept-Language, X-Currency, Content-Type` | `UpdateCartItemRequest` | `ApiResponseOfCartResponse` |
| `DELETE` | `/api/v1/cart/items/{itemId}` | Bearer | `Accept, Authorization, Accept-Language, X-Currency` | `—` | `ApiResponseOfCartResponse` |
| `DELETE` | `/api/v1/cart/remove-coupon` | Bearer | `Accept, Authorization, Accept-Language, X-Currency` | `—` | `ApiResponseOfCartResponse` |
| `GET` | `/api/v1/categories` | Public | `Accept, Accept-Language` | `—` | `ApiResponseOfIReadOnlyListOfCategoryResponse` |
| `GET` | `/api/v1/categories/{categoryId}` | Public | `Accept, Accept-Language` | `—` | `ApiResponseOfCategoryResponse` |
| `POST` | `/api/v1/checkout/place-order` | Bearer | `Accept, Authorization, Accept-Language, X-Currency, Idempotency-Key, Content-Type` | `CheckoutRequest` | `ApiResponseOfOrderDetailsResponse` |
| `POST` | `/api/v1/checkout/preview` | Bearer | `Accept, Authorization, Accept-Language, X-Currency, Content-Type` | `CheckoutRequest` | `ApiResponseOfCheckoutPreviewResponse` |
| `GET` | `/api/v1/content/{slug}` | Public | `Accept, Accept-Language` | `—` | `ApiResponseOfContentPageResponse` |
| `GET` | `/api/v1/health` | Public | `Accept` | `—` | `ApiResponseOfApiHealthDto` |
| `GET` | `/api/v1/home` | Public | `Accept, Accept-Language, X-Currency` | `—` | `ApiResponseOfHomeResponse` |
| `GET` | `/api/v1/library` | Bearer | `Accept, Authorization, Accept-Language` | `—` | `ApiResponseOfIReadOnlyListOfDigitalLibraryItemResponse` |
| `GET` | `/api/v1/library/{entitlementId}/download` | Bearer | `Accept, Authorization, Accept-Language` | `—` | `—` |
| `GET` | `/api/v1/localization/countries` | Public | `Accept` | `—` | `ApiResponseOfIReadOnlyListOfCountryResponse` |
| `GET` | `/api/v1/localization/countries/{countryCode}/regions` | Public | `Accept` | `—` | `ApiResponseOfIReadOnlyListOfRegionResponse` |
| `GET` | `/api/v1/localization/currencies` | Public | `Accept` | `—` | `ApiResponseOfIReadOnlyListOfCurrencyResponse` |
| `GET` | `/api/v1/notifications?Page, PageSize` | Bearer | `Accept, Authorization` | `—` | `ApiResponseOfNotificationListResponse` |
| `PUT` | `/api/v1/notifications/{id}/read` | Bearer | `Accept, Authorization, Content-Type` | `—` | `ApiResponseOfObject` |
| `GET` | `/api/v1/notifications/preferences` | Bearer | `Accept, Authorization` | `—` | `ApiResponseOfIReadOnlyListOfNotificationPreferenceResponse` |
| `PUT` | `/api/v1/notifications/preferences` | Bearer | `Accept, Authorization, Content-Type` | `UpdateNotificationPreferencesRequest` | `ApiResponseOfIReadOnlyListOfNotificationPreferenceResponse` |
| `PUT` | `/api/v1/notifications/read-all` | Bearer | `Accept, Authorization, Content-Type` | `—` | `ApiResponseOfMarkNotificationsReadResponse` |
| `GET` | `/api/v1/orders?Page, PageSize, Status` | Bearer | `Accept, Authorization` | `—` | `ApiResponseOfPagedResultOfOrderSummaryResponse` |
| `GET` | `/api/v1/orders/{id}` | Bearer | `Accept, Authorization` | `—` | `ApiResponseOfOrderDetailsResponse` |
| `POST` | `/api/v1/orders/{id}/cancel` | Bearer | `Accept, Authorization, Content-Type` | `—` | `ApiResponseOfOrderDetailsResponse` |
| `POST` | `/api/v1/orders/{orderId}/returns` | Bearer | `Accept, Authorization, Content-Type` | `CreateReturnRequest` | `ApiResponseOfReturnResponse` |
| `POST` | `/api/v1/payments/{paymentId}/refund` | Admin/SuperAdmin | `Accept, Authorization, Idempotency-Key, Content-Type` | `CreateRefundRequest` | `ApiResponseOfRefundResponse` |
| `POST` | `/api/v1/payments/initiate` | Bearer | `Accept, Authorization, Idempotency-Key, Content-Type` | `InitiatePaymentRequest` | `ApiResponseOfPaymentResponse` |
| `GET` | `/api/v1/payments/orders/{orderId}` | Bearer | `Accept, Authorization` | `—` | `ApiResponseOfIReadOnlyListOfPaymentDetailsResponse` |
| `POST` | `/api/v1/payments/webhooks/{provider}` | Public | `Accept, X-Bookia-Signature, Content-Type` | `—` | `ApiResponseOfPaymentWebhookResponse` |
| `GET` | `/api/v1/profile` | Bearer | `Accept, Authorization` | `—` | `ApiResponseOfUserProfileResponse` |
| `PUT` | `/api/v1/profile` | Bearer | `Accept, Authorization, Content-Type` | `UpdateProfileRequest` | `ApiResponseOfUserProfileResponse` |
| `POST` | `/api/v1/profile/avatar` | Bearer | `Accept, Authorization, Content-Type` | `multipart/form-data (object)` | `ApiResponseOfAvatarUploadResponse` |
| `PUT` | `/api/v1/profile/password` | Bearer | `Accept, Authorization, Content-Type` | `ChangePasswordRequest` | `ApiResponseOfObject` |
| `GET` | `/api/v1/returns?Page, PageSize` | Bearer | `Accept, Authorization` | `—` | `ApiResponseOfPagedResultOfReturnResponse` |
| `DELETE` | `/api/v1/reviews/{reviewId}` | Bearer | `Accept, Authorization` | `—` | `—` |
| `POST` | `/api/v1/support/contact` | Public | `Accept, Content-Type, Accept-Language` | `CreateContactMessageRequest` | `ApiResponseOfContactMessageResponse` |
| `GET` | `/api/v1/support/faqs` | Public | `Accept, Accept-Language` | `—` | `ApiResponseOfIReadOnlyListOfFaqResponse` |
| `GET` | `/api/v1/wishlist` | Bearer | `Accept, Authorization, Accept-Language, X-Currency` | `—` | `ApiResponseOfWishlistResponse` |
| `POST` | `/api/v1/wishlist/items` | Bearer | `Accept, Authorization, Accept-Language, X-Currency, Content-Type` | `AddWishlistItemRequest` | `ApiResponseOfObject` |
| `DELETE` | `/api/v1/wishlist/items/{variantId}` | Bearer | `Accept, Authorization, Accept-Language, X-Currency` | `—` | `—` |
| `POST` | `/api/v1/wishlist/items/{variantId}/move-to-cart` | Bearer | `Accept, Authorization, Accept-Language, X-Currency, Content-Type` | `—` | `ApiResponseOfCartResponse` |

## Dio client and automatic access-token refresh

Add `dio` and `flutter_secure_storage` to the Flutter app. Keep access and refresh tokens in secure storage, not preferences, source code, logs, or analytics. Build a separate refresh Dio instance without the interceptor so a failed refresh cannot recursively trigger another refresh.

```dart
import 'dart:async';
import 'package:dio/dio.dart';
import 'package:flutter_secure_storage/flutter_secure_storage.dart';

class AuthTokens {
  const AuthTokens(this.accessToken, this.refreshToken);
  final String accessToken;
  final String refreshToken;
}

class SecureTokenStore {
  SecureTokenStore(this._storage);
  final FlutterSecureStorage _storage;

  Future<String?> readAccessToken() => _storage.read(key: 'bookia.access');
  Future<String?> readRefreshToken() => _storage.read(key: 'bookia.refresh');

  Future<void> save(AuthTokens tokens) async {
    await _storage.write(key: 'bookia.access', value: tokens.accessToken);
    await _storage.write(key: 'bookia.refresh', value: tokens.refreshToken);
  }

  Future<void> clear() async {
    await _storage.delete(key: 'bookia.access');
    await _storage.delete(key: 'bookia.refresh');
  }
}

class BookiaAuthInterceptor extends Interceptor {
  BookiaAuthInterceptor({
    required Dio apiDio,
    required Dio refreshDio,
    required SecureTokenStore tokenStore,
    required String Function() languageCode,
    required String Function() currencyCode,
    required void Function() onSessionExpired,
    required void Function(Object error, StackTrace stackTrace) onRefreshError,
  })  : _apiDio = apiDio,
        _refreshDio = refreshDio,
        _tokenStore = tokenStore,
        _languageCode = languageCode,
        _currencyCode = currencyCode,
        _onSessionExpired = onSessionExpired,
        _onRefreshError = onRefreshError;

  final Dio _apiDio;
  final Dio _refreshDio;
  final SecureTokenStore _tokenStore;
  final String Function() _languageCode;
  final String Function() _currencyCode;
  final void Function() _onSessionExpired;
  final void Function(Object error, StackTrace stackTrace) _onRefreshError;
  Future<String?>? _refreshInFlight;

  @override
  Future<void> onRequest(
    RequestOptions options,
    RequestInterceptorHandler handler,
  ) async {
    options.headers.putIfAbsent('Accept', () => 'application/json');
    options.headers.putIfAbsent('Accept-Language', _languageCode);
    options.headers.putIfAbsent('X-Currency', _currencyCode);
    if (options.extra['skipAuth'] != true) {
      final token = await _tokenStore.readAccessToken();
      if (token != null && token.isNotEmpty) {
        options.headers['Authorization'] = 'Bearer $token';
      }
    }
    handler.next(options);
  }

  @override
  Future<void> onError(
    DioException error,
    ErrorInterceptorHandler handler,
  ) async {
    final request = error.requestOptions;
    final isUnauthorized = error.response?.statusCode == 401;
    final alreadyRetried = request.extra['authRetried'] == true;
    final isRefreshRequest = request.path.endsWith('/api/v1/auth/refresh');

    if (!isUnauthorized || alreadyRetried || isRefreshRequest ||
        request.extra['skipAuth'] == true) {
      handler.next(error);
      return;
    }

    String? accessToken;
    try {
      accessToken = await _refreshAccessToken();
    } on DioException catch (refreshError) {
      await _expireSession();
      handler.next(refreshError);
      return;
    } catch (refreshError, stackTrace) {
      _onRefreshError(refreshError, stackTrace);
      await _expireSession();
      handler.next(error);
      return;
    }

    if (accessToken == null) {
      await _expireSession();
      handler.next(error);
      return;
    }

    request
      ..headers['Authorization'] = 'Bearer $accessToken'
      ..extra['authRetried'] = true;
    try {
      final replay = await _apiDio.fetch<dynamic>(request);
      handler.resolve(replay);
    } on DioException catch (retryError) {
      handler.next(retryError);
    }
  }

  Future<String?> _refreshAccessToken() {
    final pending = _refreshInFlight;
    if (pending != null) return pending;

    final refresh = _performRefresh();
    _refreshInFlight = refresh;
    return refresh.whenComplete(() => _refreshInFlight = null);
  }

  Future<String?> _performRefresh() async {
    final refreshToken = await _tokenStore.readRefreshToken();
    if (refreshToken == null || refreshToken.isEmpty) return null;

    final response = await _refreshDio.post<Map<String, dynamic>>(
      '/api/v1/auth/refresh',
      data: {'refreshToken': refreshToken},
    );
    final envelope = response.data;
    if (envelope?['success'] != true || envelope?['data'] is! Map) {
      return null;
    }
    final data = Map<String, dynamic>.from(envelope!['data'] as Map);
    final tokens = AuthTokens(
      data['accessToken'] as String,
      data['refreshToken'] as String,
    );
    await _tokenStore.save(tokens);
    return tokens.accessToken;
  }

  Future<void> _expireSession() async {
    await _tokenStore.clear();
    _onSessionExpired();
  }
}

Dio createBookiaDio({
  required String baseUrl,
  required SecureTokenStore tokenStore,
  required String Function() languageCode,
  required String Function() currencyCode,
  required void Function() onSessionExpired,
  required void Function(Object error, StackTrace stackTrace) onRefreshError,
}) {
  final refreshDio = Dio(BaseOptions(
    baseUrl: baseUrl,
    connectTimeout: const Duration(seconds: 15),
    receiveTimeout: const Duration(seconds: 30),
    headers: {'Accept': 'application/json'},
  ));
  final apiDio = Dio(BaseOptions(
    baseUrl: baseUrl,
    connectTimeout: const Duration(seconds: 15),
    receiveTimeout: const Duration(seconds: 30),
    headers: {'Accept': 'application/json'},
  ));
  apiDio.interceptors.add(BookiaAuthInterceptor(
    apiDio: apiDio,
    refreshDio: refreshDio,
    tokenStore: tokenStore,
    languageCode: languageCode,
    currencyCode: currencyCode,
    onSessionExpired: onSessionExpired,
    onRefreshError: onRefreshError,
  ));
  return apiDio;
}
```

Call public auth actions with `Options(extra: {'skipAuth': true})`. Save both tokens returned by register/login/refresh. A refresh response rotates both tokens; always replace both stored values. If refresh fails, clear the session and route the user to sign-in. Do not automatically replay refresh requests or replay the same failed request more than once.

## Parsing responses and errors

```dart
class ApiErrorItem {
  const ApiErrorItem(this.code, this.property, this.message);
  final String code;
  final String? property;
  final String message;

  factory ApiErrorItem.fromJson(Map<String, dynamic> json) => ApiErrorItem(
        json['code'] as String,
        json['property'] as String?,
        json['message'] as String,
      );
}

class ApiResponse<T> {
  const ApiResponse({
    required this.success,
    required this.message,
    required this.data,
    required this.errors,
    required this.traceId,
  });

  final bool success;
  final String message;
  final T? data;
  final List<ApiErrorItem>? errors;
  final String? traceId;

  factory ApiResponse.fromJson(
    Map<String, dynamic> json,
    T Function(Object? value) decodeData,
  ) =>
      ApiResponse<T>(
        success: json['success'] as bool,
        message: json['message'] as String? ?? '',
        data: json['data'] == null ? null : decodeData(json['data']),
        errors: (json['errors'] as List<dynamic>?)
            ?.map((item) => ApiErrorItem.fromJson(
                  Map<String, dynamic>.from(item as Map),
                ))
            .toList(),
        traceId: json['traceId'] as String?,
      );
}

class BookiaApiException implements Exception {
  const BookiaApiException(this.statusCode, this.message, this.errors, this.traceId);
  final int? statusCode;
  final String message;
  final List<ApiErrorItem> errors;
  final String? traceId;

  factory BookiaApiException.fromDio(DioException error) {
    final body = error.response?.data;
    if (body is Map && body['errors'] is List) {
      final json = Map<String, dynamic>.from(body);
      final envelope = ApiResponse<Object?>.fromJson(json, (value) => value);
      return BookiaApiException(
        error.response?.statusCode,
        envelope.message,
        envelope.errors ?? const [],
        envelope.traceId,
      );
    }
    return BookiaApiException(
      error.response?.statusCode,
      error.message ?? 'Network request failed.',
      const [],
      error.response?.headers.value('X-Correlation-ID'),
    );
  }
}
```

In repositories, decode `response.data` through `ApiResponse<T>`. Surface validation errors beside the matching field, show a general message for other failures, and include `traceId` when reporting a support issue. Treat `401` as an authentication signal; `403` means authenticated but not permitted; `409` commonly indicates a state/idempotency conflict; `422` means the requested operation failed a business rule.

## Idempotent commands, uploads, and digital downloads

Generate one unpredictable idempotency key per checkout/payment/refund attempt and retain it until the attempt completes. Send the same key on a retry of that attempt; use a new key only for a new user action. A timeout does not prove that the server failed to process the operation.

Use Dio `FormData` for `POST /api/v1/profile/avatar`, `POST /api/v1/admin/books/{bookId}/images`, and `POST /api/v1/admin/books/{bookId}/variants/{variantId}/digital-assets`. Keep the request `Content-Type` boundary managed by Dio. Admin uploads require an administrator token. Digital assets are private; only download through `GET /api/v1/library/{entitlementId}/download` after the API returns an entitlement for the authenticated customer:

```dart
Future<void> downloadBook({
  required Dio dio,
  required String entitlementId,
  required String destinationPath,
}) async {
  await dio.download(
    '/api/v1/library/$entitlementId/download',
    destinationPath,
    options: Options(
      headers: {'Accept': 'application/pdf, application/epub+zip'},
    ),
  );
}
```

The library endpoint enforces ownership/entitlement, records download events, and may return PDF or EPUB bytes. Do not construct or expose a permanent storage URL. Provider payment webhooks are server-to-server; the Flutter app must never mark a payment as paid.

## Screen-to-endpoint map

| Flutter screen / flow | API operations |
|---|---|
| Sign up, sign in, session recovery | `/api/v1/auth/register`, `/login`, `/refresh`, `/logout`, `/logout-all`, `/forgot-password`, `/verify-otp`, `/reset-password`, `/google`, `/apple` |
| Home | `GET /api/v1/home` |
| Browse and search | `GET /api/v1/categories`, `/api/v1/categories/{categoryId}`, `/api/v1/books`, `/api/v1/books/{idOrSlug}` |
| Book details and ratings | `GET /api/v1/books/{idOrSlug}`, `GET /api/v1/books/{bookId}/reviews`, `POST /api/v1/books/{bookId}/reviews` |
| Wishlist | `GET /api/v1/wishlist`, `POST /api/v1/wishlist/items`, `DELETE /api/v1/wishlist/items/{variantId}`, `POST /api/v1/wishlist/items/{variantId}/move-to-cart` |
| Cart and coupon | `GET/DELETE /api/v1/cart`, `/api/v1/cart/items`, `/api/v1/cart/apply-coupon`, `DELETE /api/v1/cart/coupon`, `DELETE /api/v1/cart/remove-coupon` |
| Address book | `GET/POST /api/v1/addresses`, `PUT/DELETE /api/v1/addresses/{addressId}`, `PUT /api/v1/addresses/{addressId}/default` |
| Checkout and order confirmation | `POST /api/v1/checkout/preview`, `POST /api/v1/checkout/place-order`, `GET /api/v1/orders`, `GET /api/v1/orders/{id}`, `POST /api/v1/orders/{id}/cancel` |
| Payment | `POST /api/v1/payments/initiate`, `GET /api/v1/payments/orders/{orderId}` |
| Digital bookshelf | `GET /api/v1/library`, `GET /api/v1/library/{entitlementId}/download` |
| Profile and preferences | `GET/PUT /api/v1/profile`, `PUT /api/v1/profile/password`, `POST /api/v1/profile/avatar`, `GET/PUT /api/v1/notifications/preferences` |
| Notifications | `GET /api/v1/notifications`, `PUT /api/v1/notifications/{id}/read`, `PUT /api/v1/notifications/read-all` |
| Help and content | `GET /api/v1/support/faqs`, `POST /api/v1/support/contact`, `GET /api/v1/content/{slug}` |
| Returns | `POST /api/v1/orders/{orderId}/returns`, `GET /api/v1/returns` |
| Administration | Admin screens use `/api/v1/admin/*`; require an Admin/SuperAdmin account. User role assignment is SuperAdmin-only. |

## Pagination and catalog behavior

Catalog and history queries use one-based pages. The catalog defaults to page 1 and 20 items; supported page sizes are at most 100. Use `X-Currency` for prices and `Accept-Language` for localized names. Treat availability, prices, taxes, shipping fees, and totals as server-owned values; do not calculate checkout totals from stale client catalog data.

## Reference assets

- [OpenAPI v1](./openapi/bookia-v1.openapi.json)
- [Postman collection and environments](./postman/)
- [JSON examples](./examples/)
- [Authentication details](./AUTHENTICATION.md)
