# Grocery Billing API — Documentation

Base URL (local dev): `http://localhost:5050/api`

All requests/responses are JSON. All money fields are decimals (e.g. `45.50`). All weight fields for **loose** products are in **grams**.

---

## 1. Products API — `/api/Products`

Manages your item catalog: packed items (sold by piece) and loose items (sold by weight).

### `GET /api/Products`
**Use:** List all active products. Powers the search box on the billing screen and the product management page.

**Query params (optional):**
| Param | Type | Description |
|---|---|---|
| `search` | string | Filters by product name, case-insensitive, partial match |

**Example:** `GET /api/Products?search=rice`

**Response:** Array of Product objects.
```json
[
  {
    "id": 2,
    "name": "Basmati Rice",
    "unitType": 1,
    "unitLabel": "kg",
    "wholesalePrice": 80.00,
    "retailPrice": 95.00,
    "stockQty": 50000,
    "isActive": true,
    "createdAt": "2026-09-19T10:00:00Z"
  }
]
```
Note: `unitType` is `0` = Packed, `1` = Loose. `stockQty` for loose items is in **grams** (50000 = 50 kg).

---

### `GET /api/Products/{id}`
**Use:** Fetch one product's full details — e.g., when editing a product or showing details on the billing screen after search selection.

**Response:** Single Product object, or `404` if not found.

---

### `POST /api/Products`
**Use:** Add a new product to the catalog.

**Body:**
```json
{
  "name": "Basmati Rice",
  "unitType": 1,
  "unitLabel": "kg",
  "wholesalePrice": 80.00,
  "retailPrice": 95.00,
  "stockQty": 50000
}
```
- `unitType`: `0` for Packed (piece pricing), `1` for Loose (per-kg pricing)
- For Packed items: `wholesalePrice`/`retailPrice` = price per piece, `stockQty` = number of pieces
- For Loose items: `wholesalePrice`/`retailPrice` = price **per kg**, `stockQty` = total stock **in grams**

**Response:** `201 Created` with the new product (including generated `id`).

---

### `PUT /api/Products/{id}`
**Use:** Edit an existing product — update price, stock, name, etc. Used when restocking or changing prices.

**Body:** Same shape as `POST`.

**Response:** `200 OK` with updated product, or `404` if the product doesn't exist.

---

### `DELETE /api/Products/{id}`
**Use:** Remove a product from the catalog. This is a **soft delete** — it sets `isActive = false` rather than actually deleting the row, so old sales that reference this product still display correctly in history/reports.

**Response:** `204 No Content`, or `404` if not found.

---

## 2. Customers API — `/api/Customers`

Manages customer profiles, wholesale/retail classification, and credit balances.

### `GET /api/Customers`
**Use:** List customers — for selecting a customer during billing, or viewing your credit-customer list.

**Query params (optional):**
| Param | Type | Description |
|---|---|---|
| `search` | string | Filter by name |
| `creditOnly` | bool | If `true`, only returns customers marked as credit customers (`isCreditCustomer = true`) — useful for a "who owes me money" screen |

**Response:** Array of Customer objects. Note: `id = 1` is always the built-in **"Walk-in Customer"** used for anonymous/cash sales.

---

### `GET /api/Customers/{id}`
**Use:** Get one customer's details (name, balance, type).

---

### `POST /api/Customers`
**Use:** Register a new customer — needed only when you want to track credit/balance for them (regular cash customers don't need a profile; they use the default Walk-in Customer).

**Body:**
```json
{
  "name": "Ramesh Store",
  "phone": "9876543210",
  "customerType": 1,
  "isCreditCustomer": true
}
```
- `customerType`: `0` = Retail, `1` = Wholesale
- `isCreditCustomer`: `true` if this customer buys on credit / pays monthly

**Response:** `201 Created` with new customer (`runningBalance` always starts at `0`).

---

### `PUT /api/Customers/{id}`
**Use:** Edit a customer's details (name, phone, type, credit flag).

Note: You **cannot** edit customer `id = 1` (Walk-in Customer) — the API blocks this with a `400 Bad Request` to protect the default record.

---

### `POST /api/Customers/payments`
**Use:** Record a payment a credit customer makes against their outstanding balance — e.g., "Ramesh paid ₹500 today" without it being tied to a specific sale. This is how monthly-payment customers clear their dues.

**Body:**
```json
{
  "customerId": 5,
  "amount": 500.00,
  "note": "Paid in cash, partial settlement"
}
```

**What it does:** Creates a `Payment` record and **reduces** the customer's `runningBalance` by that amount.

**Response:**
```json
{ "id": 5, "runningBalance": 1200.00 }
```

---

### `GET /api/Customers/{id}/ledger`
**Use:** View a customer's complete transaction history — every sale they made and every payment they've given. This is the "statement" screen for a credit customer, so you (or they) can see how the current balance was arrived at.

**Response:**
```json
{
  "id": 5,
  "name": "Ramesh Store",
  "runningBalance": 1200.00,
  "sales": [
    { "id": 12, "saleDate": "...", "totalAmount": 800, "amountPaid": 0, "paymentStatus": 2 }
  ],
  "payments": [
    { "id": 3, "paymentDate": "...", "amount": 500, "note": "Paid in cash" }
  ]
}
```

---

## 3. Sales API — `/api/Sales`

This is the core billing engine — creating a sale, viewing sale history, and daily reports.

### `POST /api/Sales`
**Use:** **Create a new bill.** This is what the billing screen calls when you click "complete sale." It calculates line totals, handles wholesale/retail pricing, handles loose-item gram math, deducts stock, and updates the customer's credit balance — all in one atomic operation.

**Body:**
```json
{
  "customerId": 5,
  "priceType": 1,
  "items": [
    { "productId": 2, "quantity": 250 },
    { "productId": 7, "quantity": 3 }
  ],
  "amountPaid": 100.00
}
```
- `customerId`: omit or set to `1` for an anonymous walk-in cash sale
- `priceType`: `0` = Retail, `1` = Wholesale — determines which price list is used for **every item** in this sale
- `items[].quantity`: **grams** if the product is Loose, **piece count** if Packed
- `amountPaid`: how much cash is being handed over right now. If less than the total:
  - The shortfall is added to the customer's `runningBalance` (only makes sense for credit customers)
  - `paymentStatus` becomes `PartiallyPaid` (if some amount paid) or `Unpaid` (if `amountPaid = 0`)

**What happens internally, step by step:**
1. Looks up each product, checks there's enough stock — rejects the sale with `400` if not
2. Calculates each line's subtotal:
   - Loose: `(pricePerKg / 1000) × gramsEntered`
   - Packed: `pricePerPiece × pieceCount`
3. Deducts the sold quantity from `Product.stockQty`
4. Sums everything into `TotalAmount`
5. Compares `amountPaid` to the total — if there's a shortfall, adds it to the customer's `runningBalance`
6. Saves the sale + all line items in one transaction

**Response:**
```json
{
  "id": 15,
  "saleDate": "2026-09-19T12:30:00Z",
  "totalAmount": 380.50,
  "amountPaid": 100.00,
  "amountDue": 280.50,
  "paymentStatus": 1,
  "customerBalanceAfter": 1480.50,
  "items": [ ... ]
}
```

**Error cases:**
- `400` if any item has `quantity <= 0`
- `400` if a product doesn't exist or is inactive
- `400` if requested quantity exceeds available stock
- `404` if `customerId` doesn't exist

---

### `GET /api/Sales`
**Use:** View sale history — for a sales log/reports screen.

**Query params (optional):**
| Param | Type | Description |
|---|---|---|
| `from` | datetime | Only sales on/after this date |
| `to` | datetime | Only sales on/before this date |

**Response:** Array of Sale objects, each including customer info and full line items with product details (via EF `Include`).

---

### `GET /api/Sales/{id}`
**Use:** View one specific sale in full detail — used for reprinting a receipt or viewing a past bill.

**Response:** Single Sale object with `customer` and `items` (each item includes its `product`), or `404`.

---

### `GET /api/Sales/summary/daily`
**Use:** End-of-day summary — how much you sold, collected, and are still owed for a given day. Useful for a "Today's Summary" dashboard.

**Query params:**
| Param | Type | Required | Description |
|---|---|---|---|
| `date` | datetime | Yes | The day to summarize (time portion ignored) |

**Example:** `GET /api/Sales/summary/daily?date=2026-09-19`

**Response:**
```json
{
  "date": "2026-09-19T00:00:00",
  "totalSales": 24,
  "totalRevenue": 8450.00,
  "totalCollected": 7200.00,
  "totalOutstanding": 1250.00
}
```
- `totalSales`: number of bills made that day
- `totalRevenue`: sum of all bill totals
- `totalCollected`: sum of actual cash received
- `totalOutstanding`: difference — how much went to credit balances that day

---

## 4. Logins, Permissions & Backups

### Logging in
- `POST /api/Auth/login` with `{ "username", "password" }` returns `{ token, id, username, fullName, role, mustChangePassword }`.
  Send the token as `Authorization: Bearer <token>` on every other call.
- The seeded account is `admin` / `admin123`. Signing in with that factory-default password returns
  `mustChangePassword: true`, and **every other endpoint answers `403 PasswordChangeRequired`** until the
  password is changed.
- `POST /api/Auth/change-password` with `{ "currentPassword", "newPassword" }` changes your own password and
  returns a fresh login response (same shape as login).
- New passwords must be at least 6 characters and cannot be `admin123`.

### Who can do what
| Action | Admin | Staff |
|---|---|---|
| Bill, hold bills, view products and customers | ✅ | ✅ |
| Add a customer, record a customer payment | ✅ | ✅ |
| Add / edit / remove products (prices, stock) | ✅ | ❌ 403 |
| Edit / remove customers | ✅ | ❌ 403 |
| Void a sale | any sale | own sales, same day |
| Sales history, dashboard, users, backups | ✅ | ❌ 403 |

### Backups (Admin only) — `/api/Backup`
- `GET /api/Backup/status` — backup folder, how many automatic backups exist, date of the latest one.
- `GET /api/Backup/download` — a consistent copy of the live database (`.db` file).
- `POST /api/Backup/restore` — multipart upload (`file`). The file is rejected unless it is an undamaged
  database from this app with at least one active admin. Before restoring, the current data is saved as
  `backups/pre-restore-<date-time>.db`. No restart is needed; users should sign in again.
- An **automatic backup** is made once a day (`backups/auto-YYYY-MM-DD.db`); the newest 30 are kept.

### Configuration (`appsettings.json` or environment variables)
| Setting | Env variable | Default | Meaning |
|---|---|---|---|
| `Jwt:SigningKey` | `Jwt__SigningKey` | *(generated)* | Login-token signing secret, 32+ characters. If unset, a random key is generated on first run and stored in `jwt-signing.key` next to the database. Keep that file private. |
| `Backup:Folder` | `Backup__Folder` | `backups` next to the database | Where automatic backups go — point it at a USB drive or a synced cloud folder. |
| `Backup:KeepDays` | `Backup__KeepDays` | `30` | How many daily automatic backups to keep. |

---

## Enum Reference

**UnitType** (Product)
| Value | Meaning |
|---|---|
| 0 | Packed (sold by piece) |
| 1 | Loose (sold by weight, per kg) |

**CustomerType** (Customer, Sale.priceType)
| Value | Meaning |
|---|---|
| 0 | Retail |
| 1 | Wholesale |

**PaymentStatus** (Sale)
| Value | Meaning |
|---|---|
| 0 | Paid (fully paid at time of sale) |
| 1 | PartiallyPaid |
| 2 | Unpaid |

---

## Notes on Testing via Swagger

- Swagger UI shows all these endpoints interactively at `http://localhost:5050/swagger`
- Enum fields (`unitType`, `customerType`, `paymentStatus`) show as plain numbers in Swagger's request body — refer to the tables above
- Customer `id = 1` always exists on a fresh database — it's the seeded "Walk-in Customer"
