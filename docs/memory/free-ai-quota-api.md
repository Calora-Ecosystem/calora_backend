---
name: free-ai-quota-api
description: 5 ta bepul AI (skan+ovoz) limiti, obuna holati, obuna manbalari va RevenueCat webhook qoidalari
type: reference
---

# Bepul AI limiti, obuna holati va obuna muddati

## AI (food recognization)
- `POST food/recognization` barcha User'lar uchun ochiq; limit `AiQuotaService` orqali `PlanFeature` (Free uchun dinamik limit, Premium uchun unlimited) va `UserFeatureUsage` (key: `ai_scans`) orqali boshqariladi. Faqat muvaffaqiyatli natija yechiladi. Limit tugasa 403 `ai_free_limit_exceeded`.
- Gemini vaqtincha ishlamasa (Polly retry/timeout/circuit'dan keyin) 503 `ai_service_unavailable`, bo'sh fayl 400 `file_is_empty` — ikkalasida limit yechilmaydi. Sozlamalar: `Gemini:Resilience` (`GeminiResilience.cs`).
- `GET food/recognization/quota` → `{isPremium, unlimited, limit, used, remaining}`. Jadval `user_feature_usages` (bonus marketplace `AiScans`dan).

## Obuna
- `GET billing/subscription/my` → plan, isPremium, `status` (Free / Active / Cancelled), `managedByStore` (IAP — tarif/bekor qilish store'da), source, startsAt/endsAt, daysLeft, provider, autoRenew, nextPaymentAt (faqat yangilanadigan store obunasida), aiQuota.
- `subscriptions.cancelled_at`: RevenueCat CANCELLATION → belgilanadi (premium EndsAt gacha qoladi), UNCANCELLATION/RENEWAL/yangi to'lov → tozalanadi.
- Tarifni o'zgartirish: Payme/Click userga faol obuna ustiga yangi tarif sotib olishga ruxsat (yangi muddat joriysi tugagach boshlanadi). Store (IAP) obunasi faol bo'lsa — `user_already_subscribed`, tarif store'da o'zgartiriladi.
- **Premium = `IsActive && plan != Free`** — JWT `plan` claim, AI limit va `subscription/my` bir xil qoidada. `EndsAt` claim'da TEKSHIRILMAYDI (IAP renewal'lar tarixan EndsAt'ni yangilamagan — tekshirilsa pullik userlar premiumni yo'qotadi).
- `subscriptions.source`: Payment (default, mavjud qatorlar), Admin, Coins, Referral. Muddati o'tgan obunani `expire_granted_subscriptions` Hangfire job (*/15, `DeactivateExpired`) o'chiradi — Payme/Click, Admin, Coins, Referral. Yagona istisno: oxirgi tasdiqlangan orderi pullik IAP (amount > 0) bo'lgan `Payment` obuna — uni faqat RevenueCat EXPIRATION o'chiradi (Payme/Click hech qanday tugash xabari yubormaydi; summasi 0 IAP order store'ga bormaydi).
- `subscriptions.bonus_days`: IAP obunasi ustiga qo'shilgan referral/coin kunlari. `EndsAt = RevenueCat expiration + bonus_days`; EXPIRATION'da bonus qolsa obuna source=Referral bo'lib davom etadi.
- `AcceptPaymentAsync` idempotent (Confirmed order qayta qabul qilinmaydi) va `subscriptions` qatorini upsert qiladi (user_id unique).

## RevenueCat webhook (`billing/rc`)
- INITIAL_PURCHASE / NON_RENEWING_PURCHASE / turi yo'q → accept; RENEWAL / UNCANCELLATION / PRODUCT_CHANGE → accept + `EndsAt` sinxron (`expiration_at_ms`); CANCELLATION → `cancelled_at`; EXPIRATION → o'chirish; boshqalari (BILLING_ISSUE, TEST...) → e'tiborsiz.
- `billing/test/disable-premium` production'da 404.
