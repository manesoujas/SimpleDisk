---
name: payments
description: Use when building checkout, subscriptions, billing, invoices, refunds, marketplaces or payouts with Stripe, Paddle, Lemon Squeezy, Razorpay, Adyen or PayPal. Covers money modelling, webhooks, idempotency, SCA/3DS, tax, reconciliation and safe testing.
---

# Payments

## Rule zero: let the provider hold the risk
Use **hosted checkout or the provider's payment elements** (Stripe Checkout or Payment Element, Paddle
Checkout, Razorpay Checkout). Card data never touches your servers, which keeps you at PCI SAQ-A. Never
log or store PAN or CVC. For SaaS selling globally, a **Merchant of Record** (Paddle, Lemon Squeezy)
also handles VAT/GST and sales tax for you. Record the choice in an ADR.

## Modelling money
- Store amounts as **integer minor units** (`amount_cents: 1999`) plus an ISO currency code. Never use
  floats. Be aware of zero-decimal currencies (JPY) and three-decimal ones (KWD).
- Do the arithmetic with integers or a decimal library, and round once, at the end, with a documented
  rule.
- Keep your own `orders`/`subscriptions` tables that mirror provider IDs (`stripe_customer_id`,
  `stripe_subscription_id`). The provider is the source of truth for payment state.

## The flow that works
1. Your server creates the Checkout Session or PaymentIntent with **an idempotency key**, and the price
   comes from your server, never from the client.
2. The client completes payment (SCA/3DS handled by the provider).
3. **Fulfil only from the webhook** (`checkout.session.completed`, `payment_intent.succeeded`,
   `invoice.paid`). Never fulfil from the success-page redirect, because users close tabs.
4. The success page polls your DB for the order's state.

## Webhooks (where most payment bugs live)
- **Verify the signature** against the raw body (not the parsed JSON) with the provider SDK.
- **Idempotent handlers:** store processed event IDs and skip duplicates. Providers retry for days.
- Expect events **out of order**. Re-fetch the object from the API if ordering matters.
- Respond 2xx quickly and do heavy work in a queue. Alert on webhook failure rates.

## Subscriptions
Handle `trialing`, `active`, `past_due`, `canceled`, `unpaid` and `incomplete`. Gate access on *your*
mirrored status, updated by webhooks. Use the provider's customer portal for card updates and
cancellation. Proration and plan changes should go through the provider's API, not your own maths.

## Refunds, disputes and reconciliation
Refunds go through the API with a reason and an audit log (who, when, why). Listen for
`charge.dispute.created`. Reconcile daily: provider payouts and balance transactions against your
orders, and alert on mismatches.

## Testing
Use **test mode keys** and the provider's documented test cards (including 3DS-required and declined
cards). Use the Stripe CLI (`stripe listen --forward-to localhost:3000/api/webhooks` and
`stripe trigger ...`) to test webhooks locally. Automated tests cover: duplicate webhook → single
fulfilment, out-of-order events, failed payment → `past_due` → access revoked, and refund → access or
stock adjusted. **Never use live keys in development or CI.**
