# Độ phủ test của Lovespot.Business

Sinh bằng `scripts/coverage-business.js` từ 2 báo cáo coverlet (unit test và integration test chạy trên PostgreSQL).
Một dòng tính là đã phủ nếu bất kỳ bộ test nào chạy qua. Chỉ đo `Lovespot.Business`; Api và DataAccess được chạy qua integration
test nhưng không đo ở đây.

**Tổng: dòng 79.2% (5880/7425), nhánh 62.6% (1936/3093).**

## Theo module

| Module | Dòng | Nhánh | Dòng đã phủ / tổng |
| --- | --- | --- | --- |
| (gốc) | 100.0% | – | 71/71 |
| Accounts | 85.6% | 73.9% | 409/478 |
| Admin | 71.4% | 57.5% | 716/1003 |
| AiPlans | 95.1% | 80.6% | 626/658 |
| Billing | 33.0% | 29.6% | 190/575 |
| Bookings | 93.1% | 79.4% | 326/350 |
| Common | 90.8% | 86.1% | 69/76 |
| Jobs | 90.1% | 91.7% | 82/91 |
| Messaging | 74.2% | 46.4% | 328/442 |
| Moderation | 79.4% | 51.9% | 631/795 |
| Notifications | 93.2% | 95.5% | 96/103 |
| Places | 78.4% | 61.5% | 791/1009 |
| Relationships | 92.5% | 78.3% | 799/864 |
| Social | 82.0% | 65.6% | 746/910 |

## 15 file còn nhiều dòng chưa phủ nhất

| File | Dòng chưa phủ | Dòng | Nhánh |
| --- | --- | --- | --- |
| `Billing/AdminBillingService.cs` | 147 | 16.9% | 7.4% |
| `Billing/BillingService.cs` | 128 | 31.6% | 25.0% |
| `Admin/AdminUserService.cs` | 117 | 36.8% | 28.8% |
| `Messaging/MessagingService.cs` | 112 | 72.2% | 45.2% |
| `Places/PlaceImport.cs` | 109 | 61.9% | 77.5% |
| `Moderation/ReportService.cs` | 86 | 69.9% | 37.5% |
| `Billing/BillingCore.cs` | 84 | 30.0% | 18.2% |
| `Admin/Restore/RestoreRules.cs` | 73 | 29.8% | 38.4% |
| `Social/InteractionService.cs` | 67 | 69.3% | 52.2% |
| `Social/PostService.cs` | 59 | 75.1% | 63.4% |
| `Moderation/SanctionService.cs` | 54 | 76.2% | 73.7% |
| `Admin/Restore/RestorePlanner.cs` | 53 | 83.6% | 65.9% |
| `Places/PlaceEditService.cs` | 46 | 76.2% | 46.0% |
| `Accounts/AccountService.cs` | 46 | 86.1% | 69.4% |
| `Places/ShopService.cs` | 35 | 84.4% | 55.9% |
