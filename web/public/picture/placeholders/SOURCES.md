# Ảnh minh họa cho quán chưa có ảnh (nguồn, giấy phép)

Dùng ở `web/src/services/placeholders.ts`. Đây là ảnh **minh họa**, không phải ảnh của quán: web ghi alt "Ảnh minh họa …, không phải
ảnh thật của <tên quán>" và hiện ghi chú "Ảnh minh họa" (ảnh Unsplash: "Ảnh minh họa · Ảnh: <tác giả> / Unsplash", có link).
Quán có ảnh thật (`place_images`) luôn dùng ảnh thật.

Không dùng ảnh Foody, Google Maps, ảnh chụp quán lấy từ mạng hay ảnh có bản quyền.

## Ảnh Unsplash (Nhà hàng, Cà phê, Bánh & tráng miệng, Trà sữa)

Giấy phép: [Unsplash License](https://unsplash.com/license) (dùng miễn phí, kể cả thương mại; không bán lại ảnh, không dùng để làm
dịch vụ ảnh tương tự Unsplash). Dùng qua Unsplash API, theo [API Guidelines](https://help.unsplash.com/en/articles/2511245-unsplash-api-guidelines):

- **Hotlink**: web lấy ảnh thẳng từ `images.unsplash.com` (URL `urls.regular`, chỉ đặt `w=800&q=70&fm=webp`); **không** lưu ảnh vào repo.
- **Báo lượt tải**: `scripts/fetch-placeholders.mjs` gọi `links.download_location` đúng một lần cho mỗi ảnh được chọn.
- **Ghi công**: "Ảnh: <tác giả> / Unsplash", link hồ sơ tác giả và `unsplash.com`, kèm `utm_source=lovespot&utm_medium=referral`.
- Dữ liệu (id, URL, alt, blur_hash, tác giả, link): `web/src/data/placeholder-photos.json`. Chọn lại ảnh: chạy lại script (đọc
  hướng dẫn ở đầu file); khóa `UNSPLASH_ACCESS_KEY` để trong `.env.unsplash` ở gốc repo (không commit, `.gitignore` chặn `.env.*`).
- Chọn ngày 23/11/2026: mỗi danh mục 3 ảnh landscape, `content_filter=high`; đã xem từng ảnh: không có mặt người rõ ràng, không có
  logo, thương hiệu hay chữ nhìn thấy được.
- Trình duyệt người xem gửi IP tới Unsplash khi tải ảnh: ghi vào chính sách bản sau (TODO.md).

| Danh mục | Id ảnh | Tác giả | Trang ảnh |
| --- | --- | --- | --- |
| Nhà hàng | `YISEqk2Zbq4` | [Elist Nguyen](https://unsplash.com/@hieuanhcauam?utm_source=lovespot&utm_medium=referral) | [trang ảnh](https://unsplash.com/photos/rustic-wooden-table-with-overhead-lamps-in-dimly-lit-room-YISEqk2Zbq4?utm_source=lovespot&utm_medium=referral) |
| Nhà hàng | `iuOjmlOu88o` | [Elist Nguyen](https://unsplash.com/@hieuanhcauam?utm_source=lovespot&utm_medium=referral) | [trang ảnh](https://unsplash.com/photos/dimly-lit-cafe-interior-with-tables-and-chairs-iuOjmlOu88o?utm_source=lovespot&utm_medium=referral) |
| Nhà hàng | `DDIJ4D_GPpo` | [Nhung Le](https://unsplash.com/@nhunglee?utm_source=lovespot&utm_medium=referral) | [trang ảnh](https://unsplash.com/photos/empty-restaurant-tables-with-chairs-in-dim-lighting-DDIJ4D_GPpo?utm_source=lovespot&utm_medium=referral) |
| Cà phê | `yr9l_xQPDL0` | [99.films](https://unsplash.com/@99films?utm_source=lovespot&utm_medium=referral) | [trang ảnh](https://unsplash.com/photos/round-brown-wooden-tables-beside-black-leather-sofa-yr9l_xQPDL0?utm_source=lovespot&utm_medium=referral) |
| Cà phê | `m5D5dHWHfSk` | [Ian Valerio](https://unsplash.com/@iangvalerio?utm_source=lovespot&utm_medium=referral) | [trang ảnh](https://unsplash.com/photos/empty-store-m5D5dHWHfSk?utm_source=lovespot&utm_medium=referral) |
| Cà phê | `8BilbJReBqc` | [Daniel](https://unsplash.com/@unsplashbydan?utm_source=lovespot&utm_medium=referral) | [trang ảnh](https://unsplash.com/photos/a-restaurant-with-tables-and-chairs-and-a-painting-on-the-wall-8BilbJReBqc?utm_source=lovespot&utm_medium=referral) |
| Bánh & tráng miệng | `6iNHI8joSH0` | [Hybrid Storytellers](https://unsplash.com/@hybridstorytellers?utm_source=lovespot&utm_medium=referral) | [trang ảnh](https://unsplash.com/photos/a-slice-of-chocolate-cake-with-whipped-cream-and-cherry-6iNHI8joSH0?utm_source=lovespot&utm_medium=referral) |
| Bánh & tráng miệng | `395IoDgBxQI` | [Crazy Cake](https://unsplash.com/@locrifa?utm_source=lovespot&utm_medium=referral) | [trang ảnh](https://unsplash.com/photos/brown-and-black-sliced-cake-on-white-ceramic-plate-395IoDgBxQI?utm_source=lovespot&utm_medium=referral) |
| Bánh & tráng miệng | `xuEvSJkCTtQ` | [Shoeib Abolhassani](https://unsplash.com/@shoeibabhn?utm_source=lovespot&utm_medium=referral) | [trang ảnh](https://unsplash.com/photos/slice-of-pistachio-cake-with-cream-and-nuts-xuEvSJkCTtQ?utm_source=lovespot&utm_medium=referral) |
| Trà sữa | `P_wPicZYoPI` | [Rosalind Chang](https://unsplash.com/@rosalindjchang?utm_source=lovespot&utm_medium=referral) | [trang ảnh](https://unsplash.com/photos/two-clear-glass-jars-with-straws-P_wPicZYoPI?utm_source=lovespot&utm_medium=referral) |
| Trà sữa | `-UiQXrx9qnA` | [Jason Leung](https://unsplash.com/@ninjason?utm_source=lovespot&utm_medium=referral) | [trang ảnh](https://unsplash.com/photos/clear-plastic-cup-with-straw--UiQXrx9qnA?utm_source=lovespot&utm_medium=referral) |
| Trà sữa | `yda967ISkuI` | [Createasea](https://unsplash.com/@createasea?utm_source=lovespot&utm_medium=referral) | [trang ảnh](https://unsplash.com/photos/two-glasses-of-drink-sitting-on-top-of-a-table-yda967ISkuI?utm_source=lovespot&utm_medium=referral) |

## Ảnh của nhóm (danh mục khác)

| File | Kích thước | Nguồn | Giấy phép |
| --- | --- | --- | --- |
| `minh-hoa-mat-tien.webp` | 960 x 640, 86 KB | Ảnh chờ cũ `public/picture/placeholder.png` (1536 x 1024) của nhóm, thu nhỏ | Ảnh của nhóm (*) |

(*) `placeholder.png` là ảnh minh họa (không phải ảnh chụp quán thật) có trong frontend của nhóm từ commit đầu tiên `dab8a2d`
(LNTruongg, 11/11/2026, repo `couple-assistant`), đưa vào repo này ở `dae3958`. **Cần nhóm AI xác nhận** ảnh do nhóm tự làm hoặc tạo bằng
công cụ cho phép dùng tự do, và ghi công cụ/người làm vào bảng này. File gốc đã xóa khỏi `public/` (2,3 MB, không còn dùng); lấy lại
bằng `git show dae3958:web/public/picture/placeholder.png > placeholder.png`. Chuyển đổi: Pillow, 960 x 640 (LANCZOS), WebP quality 82.

Không dùng `public/picture/p1.jpg`–`p4.jpg`: trông như ảnh chụp quán thật, không rõ nguồn.
