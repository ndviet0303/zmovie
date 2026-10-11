## Purpose

Cho phép lưu và sử dụng nội dung catalog Việt–Anh qua quản trị, nhập liệu và các đường đọc, bảo toàn dữ liệu hiện có và định danh độc lập với ngôn ngữ.

## ADDED Requirements

### Requirement: Persist bilingual catalog fields
The system SHALL persist independent Vietnamese and English values for title names, title synopses, genre display names and episode display names. Authorized administrators SHALL be able to read and update both values. Identifiers, slugs, relationships, media URLs and user-authored content SHALL NOT be translated.

#### Scenario: Save and reload translations
- **WHEN** an authorized administrator saves different Vietnamese and English values for an in-scope field
- **THEN** both values SHALL remain independently retrievable after a new database-backed read
- **AND** editing one language SHALL NOT replace the other

#### Scenario: Unauthorized translation update
- **WHEN** a non-administrator attempts to update translations
- **THEN** the existing authorization boundary SHALL reject the update without changing stored values

### Requirement: Deterministic localized reads
All catalog display consumers SHALL return the requested non-blank translation, falling back to the other language when unavailable. Null, empty and whitespace-only values SHALL count as missing. Missing or unsupported locale SHALL select Vietnamese; case-insensitive vi/en language tags and their regional variants SHALL select the corresponding language. If both translations are missing, the text SHALL be empty and the UI SHALL use a localized placeholder where needed.

#### Scenario: Missing English translation
- **WHEN** an English catalog response includes a record with blank English text and non-blank Vietnamese text
- **THEN** that field SHALL contain the Vietnamese text without persisting it as an English translation

#### Scenario: No translation exists
- **WHEN** both versions of an optional field are blank
- **THEN** the localized field SHALL be empty without invented or machine-generated content

#### Scenario: Stable identity across locales
- **WHEN** a user changes locale while browsing by genre or opening an episode
- **THEN** the same genre membership, title slug, episode identity and selection SHALL be preserved while display names change

#### Scenario: Consistent catalog surfaces
- **WHEN** the same record appears in discovery, search, detail, playback metadata or a saved/history list using the same locale
- **THEN** its localized fields SHALL obey the same selection and fallback rules, including after caching

### Requirement: Non-destructive translation ingestion and compatibility
Schema migration and catalog ingestion SHALL preserve existing values and relationships. Imports SHALL update only translations supplied with non-blank source content. Omitted translation fields in legacy admin requests SHALL preserve stored translations; explicit edits SHALL continue to respect field validation. Existing API field names and routes SHALL remain available.

#### Scenario: Upgrade existing catalog
- **WHEN** migration runs against a database containing single-language genre and episode names
- **THEN** existing names, identifiers, relationships and title translations SHALL remain intact and readable
- **AND** new missing translations SHALL remain distinguishable from authored translations

#### Scenario: Reimport partial metadata
- **WHEN** an importer or seed processes a record without an English translation but the record already has one
- **THEN** the stored English translation SHALL remain unchanged

#### Scenario: Legacy administrator request
- **WHEN** a supported legacy request updates a name without the newly added translation field
- **THEN** it SHALL remain valid under existing validation and SHALL NOT erase the omitted translation
