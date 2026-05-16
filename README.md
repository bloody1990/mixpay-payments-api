# MixPay Payments API

csharp service — payment links, transfers, conversion quotes, fee estimates, token catalog reads.

auth: POST /v1/auth/token with api key → jwt for merchant routes. demo key `mpay_dev_acme_demo_key_2026` seeded in development.

ef core → azuresql. redis caches connection lists + fx rates.

internal retry route uses service key middleware.

config sections FeeEngine, ConversionEngine, TokenCatalog in appsettings.

see wiki specs for conversion + fees. old monolith handlers in mixpay-api-legacy if you're diffing history.
