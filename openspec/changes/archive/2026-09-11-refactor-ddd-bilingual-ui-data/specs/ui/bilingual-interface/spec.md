## Purpose

Đảm bảo người dùng và quản trị viên sử dụng giao diện Việt–Anh nhất quán, bao gồm trạng thái tương tác, thông báo và metadata hiển thị cho công cụ tìm kiếm.

## ADDED Requirements

### Requirement: Consistent bilingual interface
The system SHALL render application-authored public and admin interface text in the selected Vietnamese or English locale, including navigation, forms, validation, errors, empty/loading states, player controls, accessibility labels and SEO text. Proper names, brands, user-authored content and media tracks SHALL remain unchanged.

#### Scenario: Render each supported language
- **WHEN** a visitor or administrator opens a page in Vietnamese or English
- **THEN** its application-authored text and accessible names SHALL use that language without exposed translation keys or inline untranslated placeholders
- **AND** catalog content SHALL follow the bilingual catalog fallback contract

#### Scenario: Display an operation failure
- **WHEN** an operation fails with a known business error or an unexpected server error
- **THEN** the UI SHALL show the corresponding localized message or a safe localized generic error without exposing raw internal exception text

### Requirement: Persistent and isolated locale selection
The system SHALL preserve the user's selected locale across navigation and reloads, default to Vietnamese for absent or unsupported locale values, and isolate localized state between users. Locale changes SHALL refresh localized content and metadata without changing active catalog identity or filter identity.

#### Scenario: Switch locale on a detail page
- **WHEN** a visitor changes from Vietnamese to English and reloads the page
- **THEN** labels, available catalog translations and SEO metadata SHALL be English, with English retained after reload
- **AND** the title slug and active filters SHALL remain unchanged

#### Scenario: Render independent sessions
- **WHEN** two sessions request the same page in different supported locales
- **THEN** each SHALL receive its own localized response, including server-rendered text, without cache or hydration language leakage

#### Scenario: Unsupported locale
- **WHEN** a session contains an unsupported locale
- **THEN** the page and subsequent catalog requests SHALL use Vietnamese

### Requirement: Complete interface translations
Every application-authored translation entry SHALL have a non-empty Vietnamese and English value with matching interpolation placeholders.

#### Scenario: Missing nested translation
- **WHEN** a nested translation key or required interpolation placeholder is absent from either language
- **THEN** the automated translation verification SHALL fail and identify the mismatched path
