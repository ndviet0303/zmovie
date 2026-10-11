## Context

Xem `proposal.md` về động lực và hai delta specs về hành vi. Backend đã có Domain/Application/Infrastructure/Api; đây không phải migration kiến trúc toàn repo. Catalog có `LocalizedText`, cặp title/synopsis Việt–Anh; `Genre.Name` và `Episode.Name` hiện đơn ngữ. Frontend có `Messages`, `vi/en`, `useLocale` nhưng `genres.vue`, `useMovieDetail` còn bản dịch inline; kiểm tra parity hiện chỉ bao phủ một số nhánh.

Thay đổi cắt qua domain, persistence, contracts và giao diện nên cần design cùng kế hoạch migration. Các phát hiện khác như giá checkout khác `VipPlan` không được sửa trong change này.

## Goals / Non-Goals

**Goals:**
- Một quy tắc fallback catalog thuần domain, một nguồn UI copy hiện có và đường ghi bản dịch không phá dữ liệu.
- Tách trách nhiệm trong các luồng catalog/admin/localization được chạm; giữ kiểm tra authorization, validation, domain events và transaction hiện có.
- Đổi nội bộ từng lát nhỏ có kiểm thử tương thích, không đổi toàn bộ tên thư mục để đạt hình thức DDD.

**Non-Goals:**
- Không generic translation table, EAV/JSON translation engine, repository tổng quát, dependency mới hoặc microservice.
- Không tự dịch corpus phim, comment/tài liệu, tên riêng, media/subtitles hay nội dung người dùng.
- Không thay giá/gói VIP, logic webhook, ranking, playback startup/seeking hoặc tái cấu trúc các context không liên quan.

## Decisions

### 1. DDD trong ranh giới hiện có
Tái sử dụng `LocalizedText` trong Catalog cho normalize text và lựa chọn fallback; xử lý null/default struct an toàn. Domain không nhận HTTP/cookie/DB context, không tự đọc thời gian; application truyền timestamp cho mutation yêu cầu sự kiện. Mutation qua domain methods; importer/admin không ghi trực tiếp state. Application điều phối ports hiện có; infrastructure thực hiện mapping/query/import; API chỉ binding, authorization, kết quả.

Không đưa Catalog types vào context khác: trao đổi qua application contracts/ports đang có. Không thêm domain event cho read hoặc interface một implementation chỉ để chia file. Phương án viết lại mọi aggregate bị loại vì không cần cho hai capability.

### 2. Cột rõ ràng cho đúng hai ngôn ngữ
Giữ cột title/synopsis hiện hữu. Với genre/episode, giữ `Name` làm giá trị gốc tương thích (Vietnamese slot theo hợp đồng dữ liệu cũ), thêm `EnglishName` nullable; domain biểu diễn cặp bằng value object hiện có. Không sao chép hàng loạt `Name` sang English để giả tạo bản dịch. Dữ liệu cũ có thể mang tên riêng/ngôn ngữ khác: giữ nguyên, không tự phát hiện ngôn ngữ hoặc dịch lại.

Admin trả raw values từng ngôn ngữ bên cạnh trường tương thích; request thêm field optional. Phân biệt omitted (giữ nguyên) với explicit empty (chỉ xóa nếu validation của field cho phép). Public response giữ tên trường hiện có, giá trị được resolve theo locale. Phương án đổi tên/xóa cột hoặc bảng dịch tổng quát bị loại để giảm rủi ro migration.

### 3. Locale và fallback nhất quán
UI cookie vẫn là `zmovie-locale`, chỉ lưu `vi`/`en`. API chuẩn hóa `vi`, `en`, biến thể vùng với dấu `-`, không phân biệt hoa thường; giá trị khác mặc định `vi`. Fallback chọn bản yêu cầu nếu có nội dung, nếu không chọn bản còn lại, cuối cùng chuỗi rỗng. Không ghi fallback ngược vào DB. UI placeholder dùng dictionary, không nhét thông điệp UI vào domain.

Mọi consumer catalog (discovery/search/detail/playback metadata/library/history và projections liên quan) phải được trace. Dùng locale đã chuẩn hóa trong cache keys và refresh dữ liệu/SEO khi đổi ngôn ngữ. Sort theo tên hiển thị dùng cùng lựa chọn fallback; không ép mọi truy vấn tải toàn bộ bảng để gọi helper.

Genre display label tách khỏi filter identity: giữ slug/ID hoặc canonical filter token hiện có; không truyền label đã dịch làm bộ lọc. `Title.Genre` cũ là dữ liệu tương thích, không dịch trực tiếp token này. Khi có genre relationship, dùng display name đã resolve; với legacy value không liên kết, giữ nguyên làm fallback. Nhãn quốc gia và VIP tĩnh dùng dictionary theo mã/giá trị ổn định, không đổi dữ liệu nghiệp vụ.

### 4. UI copy và admin editor
Mở rộng `Messages`, `vi.ts`, `en.ts` theo nhóm tính năng; bỏ inline translation objects và hardcoded application copy. Giữ markup trong components, orchestration trong composables, transport trong services và contracts trong types. Chỉ tách composable khi thực sự chứa use case, không tách một helper mỗi chuỗi.

Admin form chỉnh hai bản dịch độc lập, không dùng fallback public value làm dữ liệu editable. Known API error codes ánh xạ sang UI dictionary; unknown errors hiển thị generic localized message, không đổi response contract hàng loạt. SSR, HTML language/SEO, loading/error, accessibility labels và admin cùng nằm trong checklist UI. Review/chat/assistant-generated content không được dịch tự động.

### 5. Ingestion không làm mất bản dịch
Trace từng caller của create/update trước khi đổi signature. OPhim/NguonC/TMDB và seed chỉ ghi ngôn ngữ được nguồn cung cấp rõ ràng với nội dung không trống; thiếu nguồn dịch phải giữ giá trị hiện hữu. Không đoán rằng tên gốc là tiếng Anh. Mapping source-specific ở infrastructure; normalization/invariants ở domain. Không thêm hệ thống provenance/translation queue trong change này.

### 6. Kiểm thử theo rủi ro
Tái sử dụng test projects hiện có: domain fallback và mutation; persistence round-trip/migration; admin authorization/legacy requests; importer partial update; API locale/cache/filter identity. UI parity đệ quy kiểm tra mọi key, giá trị không trống và placeholder; service/composable tests cho locale. Chạy quality gates hiện có và smoke public/admin cả hai locale, không chỉ dựa vào dictionary parity để kết luận hết hardcoded text.

## Risks / Trade-offs

- [Không có bản dịch tiếng Anh cho dữ liệu cũ] → Fallback hiển thị, editor cho phép bổ sung; không hứa dịch toàn bộ corpus.
- [Label thể loại đang được dùng làm filter] → Giữ token cũ, bổ sung display field nếu cần; test cùng tập kết quả ở hai locale.
- [Old writer không biết cột mới] → Additive fields, omitted giữ nguyên; characterization tests trước refactor.
- [Cache/SSR trộn ngôn ngữ] → Locale canonical trong keys, kiểm thử hai session độc lập và switch/reload.
- [Quét DDD biến thành rewrite] → Giới hạn call graph catalog/localization; ghi nhận nợ ngoài phạm vi, không sửa opportunistic.
- [Rollback DB xóa bản dịch mới] → Rollback application và giữ schema mở rộng; không chạy destructive down migration khi chưa export/backup.

## Migration Plan

1. Ghi nhận baseline test và inventory field/consumer trong repo; xác minh dữ liệu legacy trên fixture, không truy cập production để suy đoán.
2. Tạo migration additive cho genre/episode và cập nhật model snapshot; kiểm tra upgrade từ fixture schema cũ, đối chiếu counts, IDs, relationships và nội dung trước/sau.
3. Triển khai schema trước backend tương thích; xác minh legacy reads/writes và raw bilingual admin round-trip. Import lặp lại không được xóa bản dịch.
4. Triển khai UI dictionary/admin editor và locale propagation; kiểm tra public/admin, filter identity và SEO ở hai ngôn ngữ.
5. Nếu cần rollback, quay về application version cũ, giữ cột mới và backup. Việc chạy migration/deploy production cần yêu cầu riêng, không tự thực hiện trong refactor.
