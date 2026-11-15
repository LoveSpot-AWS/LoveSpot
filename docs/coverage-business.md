# Độ phủ test của Lovespot.Business

Sinh bằng `scripts/coverage-business.js` từ 2 báo cáo coverlet (unit test và integration test chạy trên PostgreSQL).
Một dòng tính là đã phủ nếu bất kỳ bộ test nào chạy qua. Chỉ đo `Lovespot.Business`; Api và DataAccess được chạy qua integration
test nhưng không đo ở đây.

**Tổng: dòng 73.8% (5480/7425), nhánh 57.7% (1786/3093).**

## Theo module

| Module | Dòng | Nhánh | Dòng đã phủ / tổng |
| --- | --- | --- | --- |
| (gốc) | 100.0% | – | 71/71 |
| Accounts | 85.6% | 73.9% | 409/478 |
| Admin | 71.4% | 57.5% | 716/1003 |
| AiPlans | 66.9% | 48.8% | 440/658 |
| Billing | 30.8% | 27.7% | 177/575 |
| Bookings | 90.3% | 76.5% | 316/350 |
| Common | 90.8% | 86.1% | 69/76 |
| Jobs | 22.0% | 8.3% | 20/91 |
| Messaging | 74.2% | 46.4% | 328/442 |
| Moderation | 63.1% | 38.4% | 502/795 |
| Notifications | 93.2% | 95.5% | 96/103 |
| Places | 78.4% | 61.5% | 791/1009 |
| Relationships | 92.5% | 78.3% | 799/864 |
| Social | 82.0% | 65.6% | 746/910 |

## 15 file còn nhiều dòng chưa phủ nhất

| File | Dòng chưa phủ | Dòng | Nhánh |
| --- | --- | --- | --- |
| `AiPlans/PlanService.cs` | 169 | 47.8% | 33.1% |
| `Billing/AdminBillingService.cs` | 147 | 16.9% | 7.4% |
| `Billing/BillingService.cs` | 128 | 31.6% | 25.0% |
| `Admin/AdminUserService.cs` | 117 | 36.8% | 28.8% |
| `Moderation/SanctionService.cs` | 114 | 49.8% | 48.7% |
| `Messaging/MessagingService.cs` | 112 | 72.2% | 45.2% |
| `Places/PlaceImport.cs` | 109 | 61.9% | 77.5% |
| `Moderation/ReportService.cs` | 102 | 64.3% | 30.1% |
| `Billing/BillingCore.cs` | 97 | 19.2% | 9.1% |
| `Moderation/AppealService.cs` | 73 | 56.5% | 41.7% |
| `Admin/Restore/RestoreRules.cs` | 73 | 29.8% | 38.4% |
| `Jobs/ScheduledJobs.cs` | 71 | 22.0% | 8.3% |
| `Social/InteractionService.cs` | 67 | 69.3% | 52.2% |
| `Social/PostService.cs` | 59 | 75.1% | 63.4% |
| `Admin/Restore/RestorePlanner.cs` | 53 | 83.6% | 65.9% |
