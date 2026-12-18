<div align="center">

# 🧾 InvoiceLens

**Accounts-payable automation: Claude reads invoices and receipts (PDF or photo), code verifies every number, and humans only see the exceptions.**

[![CI](https://github.com/LuuucasDev/InvoiceLens/actions/workflows/ci.yml/badge.svg)](https://github.com/LuuucasDev/InvoiceLens/actions/workflows/ci.yml)
![.NET](https://img.shields.io/badge/.NET-10_LTS-512BD4?logo=dotnet)
![Claude](https://img.shields.io/badge/AI-Claude_vision-D97757)
![License](https://img.shields.io/badge/license-MIT-blue)

</div>

---

## The problem

Finance teams type invoice data into the ERP by hand. Template-based OCR breaks every time a supplier changes the layout. And blindly trusting an AI to read a bill to be *paid* is not acceptable either.

InvoiceLens splits the job the way a careful team would:

| Step | Who | Why |
|---|---|---|
| **Read** the document | **Claude (vision)** | Understands any layout: scanned PDFs, phone photos, tables, stamps. No templates. |
| **Verify** the data | **Deterministic code** | Line math, subtotal + tax = total, CNPJ/CPF check digits, dates, duplicates. |
| **Decide** | Rules | Clean invoices are **auto-approved**. Anything suspicious goes to **review** with the exact reasons. |
| **Correct** | **Human** | The reviewer approves/rejects or fixes fields, the fix is re-validated, and every decision is audited. |

> The model is instructed to copy values, never to compute or "fix" them, so arithmetic errors in the *document* are caught by the validator instead of being silently corrected.

## 🏗️ Flow

```mermaid
flowchart LR
    U([Upload PDF / image / text]) --> X{Extractor}
    X -->|PDF, image| C[Claude vision<br/>typed JSON output]
    X -->|text, demo mode| T[Text parser]
    C --> V[InvoiceValidator<br/>math · tax ID · dates · confidence]
    T --> V
    V --> D[Duplicate check<br/>supplier + number]
    D -->|no findings| A[✅ AutoApproved]
    D -->|findings| R[🟡 NeedsReview<br/>with reasons]
    R --> H[👤 Review<br/>approve · reject · correct]
    H -->|corrected data| V2[Re-validate] --> F[Approved / Rejected + audit]
```

## Example

`samples/nota-com-erros.txt` contains four deliberate problems. The response:

```jsonc
{
  "status": "NeedsReview",
  "extractedBy": "text-parser",            // "claude-vision" for PDFs and images
  "data": { "supplierName": "Papelaria Central", "invoiceNumber": "7781", "total": 1351.00, "lineItems": [ ... ] },
  "findings": [
    { "code": "INVALID_TAX_ID",  "field": "supplierTaxId", "message": "CNPJ/CPF do fornecedor com dígito verificador inválido." },
    { "code": "LINE_MATH",       "field": "lineItems[0]",  "message": "Item \"Resma papel A4\": 20 x 32.90 = 658.00, mas a nota diz 685.00." },
    { "code": "TOTAL_MISMATCH",  "field": "total",         "message": "Subtotal + impostos (1,315.00) difere do total (1,351.00)." },
    { "code": "DUE_BEFORE_ISSUE","field": "dueDate",       "message": "Vencimento anterior à emissão." }
  ]
}
```

## ✅ Validation rules

| Code | Check |
|---|---|
| `MISSING` | Supplier, invoice number and a positive total are present |
| `INVALID_TAX_ID` | CNPJ (14 digits) or CPF (11) check digits |
| `LINE_MATH` | quantity × unit price = line total (±0.02) |
| `SUBTOTAL_MISMATCH` | Σ line totals = subtotal |
| `TOTAL_MISMATCH` | subtotal + tax = total |
| `INVALID_DATE` / `FUTURE_ISSUE_DATE` / `DUE_BEFORE_ISSUE` | Date sanity |
| `LOW_CONFIDENCE` | Model confidence < 0.8 (blurry or partial document) |
| `DUPLICATE` | Same supplier tax ID + invoice number already received |

## 🚀 Run it

```bash
git clone https://github.com/LuuucasDev/InvoiceLens.git && cd InvoiceLens
ANTHROPIC_API_KEY=sk-ant-... docker compose up --build
curl -F "file=@samples/nota-com-erros.txt" http://localhost:8080/api/v1/invoices
curl -F "file=@/path/to/any-invoice.pdf"  http://localhost:8080/api/v1/invoices   # needs the API key
```

API reference (Scalar): **http://localhost:8080**. Without an API key, the text samples still go through the whole pipeline.

## 📡 API

| Method | Route | Description |
|---|---|---|
| `POST` | `/api/v1/invoices` | Upload (PDF, PNG, JPG, WEBP, TXT): extract → validate → route |
| `GET` | `/api/v1/invoices?status=NeedsReview` | Review queue (or all invoices) |
| `GET` | `/api/v1/invoices/{id}` | Invoice with data, findings and audit fields |
| `POST` | `/api/v1/invoices/{id}/review` | Approve/reject with reviewer + note, optionally with corrected data |

## 🧪 Tests

`dotnet test`: 12 tests.

- Every validation rule.
- Parsing of the sample invoices, plus auto-approval vs review routing.
- Duplicate detection.
- Review with corrected data, re-validation and the audit trail.
- The Claude extractor with a stubbed `IChatClient`: it checks that the PDF bytes are sent as `DataContent` and that typed output is parsed.
- End-to-end HTTP flows.

## 🛠️ Tech stack

**.NET 10 (LTS)** · ASP.NET Core Minimal APIs · **Anthropic C# SDK** (vision, PDF input) · **Microsoft.Extensions.AI** (structured output) · OpenAPI + Scalar · Rate limiting · xUnit v3 · Docker · GitHub Actions

## 🗺️ Roadmap

- [ ] PostgreSQL storage + original file in blob storage
- [ ] Field-level confidence and bounding boxes for the review UI
- [ ] Purchase-order matching (3-way match: PO × invoice × goods receipt)
- [ ] Export approved invoices to the ERP via webhook

## 📄 License

MIT. See [LICENSE](LICENSE).

---

<div align="center">
Built by <a href="https://github.com/LuuucasDev">Lucas Alves</a> · Back-end engineer (C#/.NET, Python)
</div>
