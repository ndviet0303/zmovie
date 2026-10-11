## 1. Baseline và phạm vi refactor

- [x] 1.1 Đọc lại AGENTS/rules, ghi nhận git status và baseline frontend/backend tests; bảo toàn mọi thay đổi sẵn có.
- [x] 1.2 Lập inventory UI copy public/admin và các đường catalog read/write/import/cache; phân loại display text, stable token và nội dung không dịch theo design.
- [x] 1.3 Thêm characterization tests cho legacy genre/episode contracts, filter identity và update giữ trường bị omitted trước khi refactor.

## 2. Catalog domain và persistence

- [x] 2.1 Chuẩn hóa locale/fallback trong Catalog, tái sử dụng LocalizedText; test vi/en, region/case, invalid locale, blank và default value.
- [x] 2.2 Bổ sung EnglishName cho Genre/Episode qua domain methods, giữ Name và signature tương thích cần thiết; test mutation, validation và events hiện có.
- [x] 2.3 Cập nhật persistence mappings/snapshot và tạo migration additive, không đổi hoặc xóa cột cũ.
- [x] 2.4 Kiểm tra migration trên fixture schema cũ và round-trip hai ngôn ngữ; xác minh IDs, relationships, counts và nội dung cũ không đổi.

## 3. Application, API và ingestion

- [x] 3.1 Mở rộng admin contracts/handlers cho raw bilingual fields của title, synopsis, genre và episode; omitted giữ nguyên, explicit empty theo validation, authorization không đổi.
- [x] 3.2 Refactor các đường ghi được chạm: domain giữ invariants, application điều phối, infrastructure lưu/import, API mỏng; không thêm tầng/interface tổng quát hoặc chạm billing.
- [x] 3.3 Cập nhật OPhim/NguonC/TMDB và catalog seeds theo mapping ngôn ngữ có thật; thêm tests import thiếu bản dịch và chạy lặp không xóa nội dung đã lưu.
- [x] 3.4 Áp dụng locale/fallback cho catalog detail/list, genre, episode/playback metadata và sort theo tên; giữ canonical genre filter token độc lập display name.
- [x] 3.5 Truyền locale qua discovery/search/library/history và các consumer catalog khác trong inventory; sửa cache keys có dữ liệu localized và test isolation giữa vi/en.
- [x] 3.6 Chạy tests API cho legacy payloads, bilingual raw/public responses, unauthorized writes, fallback, pagination và filter identity không đổi theo locale.

## 4. Giao diện song ngữ

- [x] 4.1 Mở rộng Messages và dictionaries hiện có; thêm recursive parity, non-empty và interpolation placeholder tests cho toàn bộ cấu trúc.
- [x] 4.2 Chuẩn hóa useLocale và locale propagation qua services/composables; test persistence, invalid cookie, switch/reload và giữ active route/filter identity.
- [x] 4.3 Di chuyển copy của shared navigation/layout, auth/profile, static/legal pages và accessibility labels vào dictionaries; giữ nguyên thương hiệu và ý nghĩa nội dung.
- [x] 4.4 Di chuyển copy của discovery/browse/genres/detail/library vào dictionaries, gồm SEO, placeholder, loading và error states; tách orchestration khỏi views khi cần.
- [x] 4.5 Di chuyển copy UI của player/party/assistant/notifications/VIP vào dictionaries, không dịch user content hoặc đổi playback/payment behavior.
- [x] 4.6 Hoàn thiện bản dịch admin; bổ sung editor hai ngôn ngữ cho genre/episode và kiểm tra title/synopsis editor dùng raw values, không ghi public fallback thành bản dịch.
- [x] 4.7 Ánh xạ known API errors và generic unexpected errors sang UI copy; xác minh admin form lưu một ngôn ngữ không làm mất ngôn ngữ còn lại.
- [x] 4.8 Rà inventory lần cuối: không còn application copy ngoài dictionaries không có lý do; kiểm tra localized metadata, HTML language, cache và hydration giữa hai session.

## 5. Verification và bàn giao

- [x] 5.1 Chạy backend test suite và architecture/domain-time checks hiện có; đối chiếu baseline, giải quyết regression trong phạm vi.
- [x] 5.2 Chạy frontend bun test, bun run lint, bun run typecheck và bun run build; ghi kết quả thực tế.
- [x] 5.3 Smoke UI public/admin cả vi/en: navigation, filters, detail, player controls, save/history, validation, SEO, editing translations và reload; ghi rõ fallback do dữ liệu chưa dịch.
- [x] 5.4 Ghi hướng dẫn rollout schema → backend → frontend và rollback application giữ cột dịch; không deploy/migrate production khi chưa được yêu cầu.
- [x] 5.5 Review diff xác nhận không đổi giá VIP, stable identifiers, quyền truy cập hoặc playback behavior; cập nhật checklist và chạy OpenSpec validation.
