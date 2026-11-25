# Độ phủ test của Lovespot.Business

Sinh bằng `scripts/coverage-business.js` từ 2 báo cáo coverlet (unit test và integration test chạy trên PostgreSQL).
Một dòng tính là đã phủ nếu bất kỳ bộ test nào chạy qua. Chỉ đo `Lovespot.Business`; Api và DataAccess được chạy qua integration
test nhưng không đo ở đây.

**Tổng: dòng 84.9% (6717/7910), nhánh 67.7% (2190/3237).**

## Theo module

| Module | Dòng | Nhánh | Dòng đã phủ / tổng |
| --- | --- | --- | --- |
| (gốc) | 100.0% | – | 76/76 |
| Accounts | 85.6% | 73.9% | 409/478 |
| Admin | 84.6% | 63.5% | 893/1056 |
| AiPlans | 95.8% | 85.5% | 640/668 |
| Billing | 41.0% | 36.4% | 240/585 |
| Bookings | 93.7% | 80.1% | 329/351 |
| Common | 94.7% | 88.9% | 72/76 |
| Jobs | 93.4% | 91.7% | 85/91 |
| Messaging | 74.3% | 46.4% | 329/443 |
| Moderation | 89.3% | 65.8% | 755/845 |
| Notifications | 93.2% | 95.5% | 96/103 |
| Places | 91.5% | 72.2% | 1248/1364 |
| Relationships | 92.5% | 78.3% | 799/864 |
| Social | 82.0% | 65.6% | 746/910 |

## 15 file còn nhiều dòng chưa phủ nhất

| File | Dòng chưa phủ | Dòng | Nhánh |
| --- | --- | --- | --- |
| `Billing/BillingService.cs` | 128 | 31.6% | 25.0% |
| `Messaging/MessagingService.cs` | 112 | 72.3% | 45.2% |
| `Billing/AdminBillingService.cs` | 108 | 40.7% | 25.0% |
| `Billing/BillingCore.cs` | 84 | 30.0% | 22.7% |
| `Admin/Restore/RestoreRules.cs` | 73 | 29.8% | 38.4% |
| `Social/InteractionService.cs` | 67 | 69.3% | 52.2% |
| `Social/PostService.cs` | 59 | 75.1% | 63.4% |
| `Admin/Restore/RestorePlanner.cs` | 53 | 83.6% | 65.9% |
| `Moderation/ReportService.cs` | 50 | 82.6% | 53.4% |
| `Accounts/AccountService.cs` | 46 | 86.1% | 69.4% |
| `Places/PlaceEditService.cs` | 42 | 77.7% | 46.7% |
| `Billing/BillingDtos.cs` | 23 | 62.9% | 50.0% |
| `Social/ReactionTypeAdminService.cs` | 22 | 67.6% | 45.5% |
| `Places/PlaceImport.cs` | 21 | 93.9% | 87.9% |
| `Bookings/BookingService.cs` | 21 | 93.0% | 81.0% |

## Module và nhóm use case

Đối chiếu từng use case với backend, giao diện, test: `docs/fe-coverage.md`.

| Module | Nhóm use case |
| --- | --- |
| Accounts | UC-ACC |
| Relationships | UC-MAT |
| Messaging | UC-MSG |
| Places | UC-PLC |
| Social | UC-SOC |
| AiPlans | UC-AI-01..03 |
| Billing | UC-AI-04..07 (đang tắt bán gói, BR-AI-18) |
| Bookings | UC-BKG |
| Moderation | UC-MOD |
| Admin | UC-ADM, tham số vận hành (BR-ADM-12) |
| Notifications | thông báo (mọi nhóm) |
| Jobs | việc định kỳ (UC-AI-07, UC-BKG-06, UC-MOD-08) |
