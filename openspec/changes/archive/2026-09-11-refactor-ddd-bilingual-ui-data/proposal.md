## Why

ZMovie đã có backend bốn tầng và từ điển Việt–Anh nhưng bản dịch còn phân tán, một số nội dung catalog trong DB chỉ có một ngôn ngữ. Cần hoàn thiện song ngữ xuyên suốt UI–API–DB và chỉnh trách nhiệm nghiệp vụ ngay trong kiến trúc hiện có, tránh một đợt viết lại toàn hệ thống.

## What Changes

- Chuẩn hóa giao diện public và admin, thông báo, validation, accessibility labels và SEO theo locale Việt–Anh qua từ điển hiện có.
- Hoàn thiện dữ liệu catalog song ngữ: tên/tóm tắt phim hiện có, tên thể loại và tên tập; giữ nguyên định danh, slug, mã lọc và nội dung người dùng.
- Cho phép quản trị nhập và đọc lại hai bản dịch; importer/seed không xóa bản dịch đã có khi nguồn thiếu ngôn ngữ tương ứng.
- Thống nhất fallback khi bản dịch trống và truyền locale xuyên suốt các đường đọc, cache và UI.
- Refactor các luồng bị chạm theo DDD: quy tắc nội dung ở domain, điều phối ở application, lưu trữ/import ở infrastructure, UI/HTTP mỏng. Tái sử dụng abstraction hiện có, không thêm framework hay tầng tổng quát.
- Migration bổ sung, giữ dữ liệu cũ và tương thích client hiện tại. Không đổi giá VIP, thanh toán, quyền truy cập hoặc playback behavior.

## Capabilities

### New Capabilities

- `ui/bilingual-interface`: Giao diện Việt–Anh nhất quán, locale persistence, SEO và kiểm tra đầy đủ bản dịch.
- `catalog/bilingual-content`: Lưu, quản trị, nhập và đọc nội dung catalog Việt–Anh an toàn với fallback và định danh ổn định.

### Modified Capabilities

Không thay đổi yêu cầu layout, discovery, playback hay billing hiện có; các capability mới bổ sung hợp đồng song ngữ xuyên suốt.

## Impact

- Frontend: `app/i18n`, `useLocale`, pages/components, feature composables, services/types và tests hiện có.
- Backend: Catalog domain/application, admin contracts, read projections, persistence mappings/migrations, importer/seed và các consumer đọc catalog.
- DB: thêm bản dịch còn thiếu cho genre/episode; không đổi tên bảng/cột cũ hoặc xóa dữ liệu. Không biến mọi chuỗi DB thành bản dịch.
- Không dịch comment/tài liệu/code identifiers, tên người, URL, phụ đề/audio, nội dung chat/review hoặc nội dung AI do người dùng tạo. Nhãn quốc gia/gói VIP cố định thuộc UI; không tạo bảng dịch hay đổi nghiệp vụ cho chúng.
- Kiểm tra domain, API compatibility, migration round-trip, dictionary parity và quality gates hiện có; không cần dependency mới.
