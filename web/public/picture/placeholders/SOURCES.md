# Ảnh minh họa cho quán chưa có ảnh (nguồn, giấy phép)

Dùng ở `web/src/services/placeholders.ts`. Đây là ảnh **minh họa**, không phải ảnh của quán: web ghi alt "Ảnh minh họa …, không phải
ảnh thật của <tên quán>" và hiện nhãn hoặc tooltip "Ảnh minh họa". Quán có ảnh thật (`place_images`) luôn dùng ảnh thật.

Chỉ dùng ảnh nhóm tự có hoặc ảnh có giấy phép dùng tự do (CC0, public domain). **Không** dùng ảnh Foody, Google Maps, ảnh chụp quán
lấy từ mạng hay ảnh có bản quyền. Mỗi ảnh webp, dưới 150 KB, tỉ lệ 3:2 (960 x 640).

## Ảnh đang dùng

| File | Kích thước | Nguồn | Giấy phép |
| --- | --- | --- | --- |
| `minh-hoa-mat-tien.webp` | 960 x 640, 86 KB | Toàn bộ ảnh chờ cũ `public/picture/placeholder.png` (1536 x 1024) của nhóm | Ảnh của nhóm (*) |
| `minh-hoa-ban-hien.webp` | 960 x 640, 63 KB | Cắt từ cùng ảnh đó, vùng (180, 330)–(1080, 930): bàn ghế ngoài hiên | Ảnh của nhóm (*) |
| `minh-hoa-loi-vao.webp` | 960 x 640, 45 KB | Cắt từ cùng ảnh đó, vùng (770, 330)–(1520, 830): cửa, bảng phấn | Ảnh của nhóm (*) |

(*) `placeholder.png` là ảnh minh họa (không phải ảnh chụp quán thật) có trong frontend của nhóm từ commit đầu tiên `dab8a2d`
(LNTruongg, 11/11/2026, repo `couple-assistant`), đưa vào repo này ở `dae3958`. **Cần nhóm AI xác nhận** ảnh do nhóm tự làm hoặc tạo bằng
công cụ cho phép dùng tự do, và ghi công cụ/người làm vào bảng này. File gốc đã xóa khỏi `public/` ngày 23/11/2026 (2,3 MB, không còn
dùng); lấy lại bằng `git show dae3958:web/public/picture/placeholder.png > placeholder.png`.

Chuyển đổi: Pillow, cắt vùng ở trên, thu về 960 x 640 (LANCZOS), WebP quality 82, method 6.

Không dùng `public/picture/p1.jpg`–`p4.jpg`: trông như ảnh chụp quán thật, không rõ nguồn.

## Gán theo danh mục (tạm thời)

Chưa có ảnh riêng cho từng danh mục nên **Nhà hàng**, **Cà phê**, **Bánh & tráng miệng** cùng dùng ba ảnh trên (thứ tự khác nhau);
danh mục khác dùng `minh-hoa-mat-tien.webp`. Ảnh chọn theo hash FNV-1a của id quán: cùng quán luôn cùng ảnh.

## Cần bổ sung (để mỗi danh mục có ảnh riêng)

Cùng phong cách với ảnh hiện tại (tranh minh họa ấm, ánh đèn vàng, tông đỏ rượu và kem của Lovespot; không có chữ, logo, tên quán
hay người nhận diện được). 960 x 640, webp dưới 150 KB. Ghi nguồn và giấy phép vào bảng trên khi thêm.

| Danh mục | File đề xuất | Nội dung |
| --- | --- | --- |
| Nhà hàng | `nha-hang-1.webp` | Bàn ăn hai người trong nhà hàng, nến, ly, đĩa |
| Nhà hàng | `nha-hang-2.webp` | Mặt tiền nhà hàng buổi tối, mái hiên, đèn treo |
| Nhà hàng | `nha-hang-3.webp` | Món ăn Việt bày trên bàn gỗ (tô phở, đĩa cơm), nhìn từ trên |
| Cà phê | `ca-phe-1.webp` | Ly cà phê phin, bàn nhỏ cạnh cửa sổ |
| Cà phê | `ca-phe-2.webp` | Góc quán cà phê có cây xanh, ghế mây |
| Cà phê | `ca-phe-3.webp` | Ban công cà phê nhìn ra phố buổi chiều |
| Bánh & tráng miệng | `banh-1.webp` | Tủ kính bánh ngọt, bánh kem |
| Bánh & tráng miệng | `banh-2.webp` | Bàn có bánh ngọt, ly trà sữa hoặc kem |
| Bánh & tráng miệng | `banh-3.webp` | Mặt tiền tiệm bánh nhỏ, mái hiên |

Thêm ảnh: chép file vào thư mục này, sửa `BY_CATEGORY` trong `web/src/services/placeholders.ts`.
