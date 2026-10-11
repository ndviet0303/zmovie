## MODIFIED Requirements

### Requirement: Enriched Title Metadata Representation
The system SHALL store and expose comprehensive movie metadata including actor lists with real profile photos and character names, director biographies, country tags, official YouTube trailer embeds, and official 4K backdrops and posters enriched from The Movie Database (TMDB) API and Cloudflare R2 demo titles, and MUST present title details in a two-column layout featuring a floating poster, metadata chips (`IMDb`, `T16`, release year, season/episode progress), circular cast avatars, and a weekly top 10 ranking leaderboard. Episode counts, episode lists, and ratings shown on title cards and detail pages SHALL come from catalog data; when the catalog does not provide a value, the interface SHALL omit it rather than display a placeholder or fabricated value.

#### Scenario: Displaying movie detail with NguonC metadata
- **WHEN** a user visits a movie detail page populated from NguonC or R2 demo data
- **THEN** the system SHALL display the list of starring actors with circular photo avatars, director names, country of production, status badge ("Đã chiếu"), action bar (`▶ Xem Ngay`, favorites, share, review rating), and tabbed views for episodes, gallery, and recommendations

#### Scenario: Episode tab lists the title's real episodes
- **WHEN** a user opens the episodes tab on a detail page for a title with playable episodes
- **THEN** the system SHALL list exactly the episodes available for playback, in order, each linking to its watch page, and the episode-progress chip SHALL show the same count

#### Scenario: Episode data unavailable
- **WHEN** a detail page or title card is rendered and the catalog provides no episode data for the title
- **THEN** the system SHALL NOT display a numbered episode list, an episode count, or an episode badge, and SHALL keep the `▶ Xem Ngay` action available

#### Scenario: Rating not provided by the catalog
- **WHEN** a title card is rendered for a title whose catalog data has no rating
- **THEN** the system SHALL NOT display a rating badge

#### Scenario: Playing trailer in a preview modal
- **WHEN** a user clicks the "Watch Trailer" button on a title card or detail page
- **THEN** the system SHALL open a modal dialog embedding the responsive trailer video player without navigating away from the page

#### Scenario: Displaying movie detail with TMDB 4K enrichment
- **WHEN** a user visits a movie detail page enriched by TMDB
- **THEN** the system SHALL display high-resolution 4K backdrops, official YouTube trailer embeds, actor portrait avatars with character names, and verified release information

#### Scenario: TMDB fallback to catalog crawler metadata
- **WHEN** a title cannot be matched against TMDB API
- **THEN** the system SHALL seamlessly fall back to default metadata imported from NguonC or OPhim without broken image links or missing fields

#### Scenario: Displaying weekly top 10 leaderboard
- **WHEN** a user views the detail page sidebar
- **THEN** the system SHALL render a ranked list from 1 to 10 featuring outlined rank numbers, poster thumbnails, title names, and release metadata
