import { computed, onMounted, ref } from "vue";
import {
  fetchCatalogPlayback,
  fetchCatalogTitleBySlug,
  fetchCatalogTitles,
  fetchTitleReviews,
} from "~/services/catalog.service";
import {
  fetchUserLibrary,
  removeTitleFromLibrary,
  saveTitleToLibrary,
  submitTitleReview,
} from "~/services/library.service";

export async function useMovieDetail() {
  const route = useRoute();
  const { locale, setLocale: setGlobalLocale, messages } = useLocale();
  const slug = computed(() => String(route.params.slug));

  const titleAsync = useAsyncData(
    () => `movie-${slug.value}-${locale.value}`,
    () => fetchCatalogTitleBySlug(slug.value, locale.value),
  );
  const catalogAsync = useAsyncData(
    () => `movie-recommendations-${locale.value}`,
    () => fetchCatalogTitles({ locale: locale.value }),
  );
  const reviewsAsync = useAsyncData(
    () => `movie-reviews-${slug.value}`,
    () => fetchTitleReviews(slug.value),
  );
  // Client-only: the playback response can carry short-lived signed stream URLs.
  const { data: playback } = useAsyncData(
    () => `movie-playback-${slug.value}`,
    () => fetchCatalogPlayback(slug.value),
    { server: false, lazy: true },
  );

  useZMovieSeo({
    title: computed(
      () =>
        titleAsync.data.value?.title ??
        messages.value.movieDetail.seoDefaultTitle,
    ),
    description: computed(
      () =>
        titleAsync.data.value?.synopsis ??
        messages.value.movieDetail.seoDefaultDesc,
    ),
    image: computed(() => titleAsync.data.value?.posterUrl),
    type: "video.movie",
  });

  const [
    { data: title, error },
    { data: catalog },
    { data: reviews, refresh: refreshReviews },
  ] = await Promise.all([titleAsync, catalogAsync, reviewsAsync]);

  const isSaved = ref(false);
  const isTrailerOpen = ref(false);
  const actionNotice = ref("");
  const reviewRating = ref(0);
  const reviewComment = ref("");
  const isSubmittingReview = ref(false);

  const copy = computed(() => messages.value.movieDetail);

  const episodeList = computed(() =>
    (playback.value?.episodes ?? []).map((ep) => ({
      episodeNumber: ep.number,
      title: ep.name,
    })),
  );

  const related = computed(() =>
    (catalog.value?.items ?? [])
      .filter((item) => item.slug !== title.value?.slug)
      .slice(0, 5),
  );

  async function setLocale(nextLocale: "vi" | "en") {
    if (nextLocale === locale.value) return;
    setGlobalLocale(nextLocale);
    await refreshNuxtData([
      `movie-${slug.value}-${nextLocale}`,
      `movie-recommendations-${nextLocale}`,
    ]);
  }

  async function loadSavedState() {
    try {
      const library = await fetchUserLibrary(locale.value);
      isSaved.value = library.saved.some(
        (item) => item.slug === title.value?.slug,
      );
    } catch {
      isSaved.value = false;
    }
  }

  async function toggleSaved() {
    if (!title.value) return;
    try {
      if (isSaved.value) {
        await removeTitleFromLibrary(title.value.slug);
      } else {
        await saveTitleToLibrary(title.value.slug);
      }
      isSaved.value = !isSaved.value;
      actionNotice.value = isSaved.value
        ? copy.value.savedNotice
        : copy.value.removedNotice;
    } catch {
      actionNotice.value = copy.value.signIn;
    }
  }

  function openTrailer() {
    isTrailerOpen.value = true;
  }

  function closeTrailer() {
    isTrailerOpen.value = false;
  }

  async function shareTitle() {
    if (!title.value) return;
    try {
      if (navigator.share) {
        await navigator.share({
          title: title.value.title,
          url: window.location.href,
        });
      } else {
        await navigator.clipboard.writeText(window.location.href);
        actionNotice.value = copy.value.copied;
      }
    } catch {
      // Clipboard/share failures do not block the movie details page.
    }
  }

  async function submitReview() {
    if (!title.value || isSubmittingReview.value) return;
    const commentText = reviewComment.value.trim();
    const ratingValue = reviewRating.value > 0 ? reviewRating.value : 10;
    if (!commentText && reviewRating.value < 1) return;
    isSubmittingReview.value = true;
    try {
      await submitTitleReview(title.value.slug, {
        rating: ratingValue,
        comment: commentText || null,
      });
      reviewComment.value = "";
      actionNotice.value = copy.value.submitted;
      await refreshReviews();
    } catch {
      actionNotice.value = copy.value.signIn;
    } finally {
      isSubmittingReview.value = false;
    }
  }

  function formattedDate(value: string) {
    return new Intl.DateTimeFormat(locale.value === "vi" ? "vi-VN" : "en-US", {
      day: "numeric",
      month: "short",
      year: "numeric",
    }).format(new Date(value));
  }

  onMounted(() => {
    void loadSavedState();
  });

  return {
    locale,
    title,
    error,
    catalog,
    reviews,
    isSaved,
    isTrailerOpen,
    actionNotice,
    reviewRating,
    reviewComment,
    isSubmittingReview,
    copy,
    episodeList,
    related,
    formattedDate,
    setLocale,
    toggleSaved,
    openTrailer,
    closeTrailer,
    shareTitle,
    submitReview,
  };
}
