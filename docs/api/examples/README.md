# API examples

The `*.response.json` catalog and home files were captured from the verified local API during Phase 10. They contain public catalogue seed data and no credentials.

Request files use the current DTO field names. Replace IDs and placeholder values before sending them. Token values in the authentication response example are deliberately redacted placeholders, not valid credentials.

| File | Endpoint / purpose |
|---|---|
| `auth-register.request.json` | `POST /api/v1/auth/register` |
| `auth-success.response.json` | Successful authentication response envelope |
| `api-error.response.json` | Standard validation/authorization error envelope |
| `cart-add-item.request.json` | `POST /api/v1/cart/items` |
| `checkout-place-order.request.json` | `POST /api/v1/checkout/place-order` |
| `admin-inventory-adjust.request.json` | `POST /api/v1/admin/inventory/adjust` |
| `home.response.json` | Live `GET /api/v1/home` response |
| `catalog-books.response.json` | Live `GET /api/v1/books?page=1&pageSize=1` response |
| `catalog-categories.response.json` | Live `GET /api/v1/categories` response |
