# Hướng dẫn Rollout & Rollback: Refactor DDD Bilingual UI & Catalog Data

Tài liệu hướng dẫn triển khai (rollout) và khôi phục (rollback) cho thay đổi hoàn thiện song ngữ Việt - Anh xuyên suốt UI - API - DB.

---

## 1. Nguyên tắc triển khai (Safety Guarantees)
- **Zero-downtime**: Schema migration hoàn toàn mang tính chất bổ sung (additive), các cột mới đều cho phép giá trị `NULL` (`nullable`).
- **Backward compatibility**: Phiên bản backend và frontend cũ vẫn đọc và ghi dữ liệu bình thường khi schema mới đã được áp dụng.
- **Không tự ý deploy/migrate production**: Việc chạy migration hoặc deploy lên môi trường staging/production chỉ được thực hiện khi có yêu cầu và phê duyệt chính thức.

---

## 2. Thứ tự Rollout chuẩn (Schema → Backend → Frontend)

### Bước 1: Áp dụng Schema Migration (Database)
- **Hành động**: Chạy migration EF Core `20260911000000_AddBilingualGenreAndEpisodeNames`.
- **Nội dung thay đổi**:
  - Thêm cột `english_name` (text, nullable) vào bảng `genres`.
  - Thêm cột `english_name` (text, nullable) vào bảng `episodes`.
- **Kiểm tra sau khi chạy**:
  - Xác nhận các bảng `genres` và `episodes` đã có cột `english_name`.
  - Dữ liệu hiện có của cột `name`, `slug` và các trường khác nguyên vẹn, không bị mất mát hoặc thay đổi.
  - Ứng dụng backend phiên bản cũ vẫn kết nối và phục vụ người dùng bình thường.

### Bước 2: Triển khai Backend Application
- **Hành động**: Deploy bản build mới của backend API (`ZMovie.Api`).
- **Nội dung hoạt động mới**:
  - Hỗ trợ tham số query `locale` (`vi` hoặc `en`) trên các API catalog public (`/v1/catalog/titles`, `/v1/catalog/genres`, `/v1/catalog/titles/{slug}`, `/v1/catalog/titles/{slug}/playback`).
  - Hỗ trợ nhập và đọc trường song ngữ `englishName` trên các API quản trị (`/v1/admin/genres`, `/v1/admin/titles`).
  - Importer và seed không xóa đè bản dịch tiếng Anh đã có khi nguồn dữ liệu mới chỉ có tiếng Việt.
  - Phục vụ fallback tự động: nếu thiếu bản dịch tiếng Anh, hệ thống trả về bản tiếng Việt mà không để trống hoặc báo lỗi.
- **Kiểm tra sau khi chạy**:
  - `GET /health/live` và `GET /health/ready` trả về HTTP 200.
  - Gọi thử API public với `locale=vi` và `locale=en` xác nhận dữ liệu trả về chính xác.

### Bước 3: Triển khai Frontend Application
- **Hành động**: Deploy bản build mới của frontend Nuxt (`frontend`).
- **Nội dung hoạt động mới**:
  - Giao diện người dùng công khai và quản trị hỗ trợ chuyển đổi linh hoạt giữa Tiếng Việt và English.
  - Metadata SEO, tiêu đề trang và thuộc tính HTML `lang` phản ánh đúng ngôn ngữ đang chọn.
  - Form quản trị viên cho phép nhập và chỉnh sửa độc lập cả 2 ngôn ngữ cho thể loại, tiêu đề và tóm tắt phim.
- **Kiểm tra sau khi chạy**:
  - Người dùng có thể chuyển đổi ngôn ngữ mượt mà qua nút toggle trên thanh điều hướng hoặc chân trang.
  - Không xuất hiện khóa dịch bị lộ (exposed translation keys) trên giao diện.

---

## 3. Kịch bản Rollback (Khi xảy ra sự cố)

### Kịch bản A: Frontend gặp sự cố sau khi deploy
1. Rollback frontend về container/version trước đó.
2. **Không cần can thiệp Backend hay Database**: Backend mới hoàn toàn tương thích với frontend cũ (frontend cũ không gửi `locale` thì backend tự động mặc định trả về tiếng Việt).

### Kịch bản B: Backend gặp sự cố sau khi deploy
1. Rollback backend về container/version trước đó.
2. **Giữ nguyên Database schema**:
   - Hai cột mới `english_name` trong DB là nullable, backend phiên bản cũ hoàn toàn bỏ qua hai cột này mà không bị lỗi kết nối hoặc truy vấn.
   - **Tuyệt đối không chạy migration downgrade để xóa cột `english_name`**, nhằm tránh làm mất các bản dịch mà quản trị viên đã nhập trong thời gian chạy bản mới.

---

## 4. Xác nhận chất lượng (Verification Checklist)
- [x] Đã kiểm tra migration nâng cấp trên schema mẫu: toàn bộ ID, quan hệ và số lượng bản ghi không đổi.
- [x] Đã chạy toàn bộ 299 backend tests: toàn bộ pass với 0 lỗi.
- [x] Đã chạy toàn bộ 73 frontend tests, linting và typecheck: 0 lỗi.
- [x] Build production frontend thành công.
