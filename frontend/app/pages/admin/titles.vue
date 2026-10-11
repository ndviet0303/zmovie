<script setup lang="ts">
import { Pencil, Star, Trash2 } from "@lucide/vue";

const { locale, messages } = useLocale();

definePageMeta({ layout: "admin", middleware: "admin" });
useHead({
  title: computed(() => `${messages.value.admin.titles} — ZMovie admin`),
});
const {
  search,
  genreFilter,
  typeFilter,
  featuredFilter,
  result,
  genres,
  pending,
  errorMessage,
  notice,
  editing,
  form,
  isSaving,
  formError,
  deleteTarget,
  isDeleting,
  featuredPending,
  scheduleSearch,
  applyFilters,
  changePage,
  openEditor,
  closeEditor,
  saveTitle,
  toggleFeatured,
  confirmDelete,
} = useAdminTitles();
</script>

<template>
  <div class="space-y-6">
    <AdminPageHeader
      :title="messages.admin.titles"
      description="Sửa thông tin, bật/tắt nổi bật và xoá phim khỏi catalog."
    />

    <div class="grid gap-3 sm:grid-cols-2 xl:grid-cols-4">
      <input
        v-model="search"
        type="search"
        placeholder="Tìm theo tên hoặc slug…"
        class="h-11 rounded-xl border border-border bg-input px-4 text-sm outline-none transition focus:border-primary"
        @input="scheduleSearch"
      />
      <select
        v-model="genreFilter"
        class="h-11 rounded-xl border border-border bg-input px-4 text-sm outline-none transition focus:border-primary"
        @change="applyFilters"
      >
        <option value="">Tất cả thể loại</option>
        <option v-for="genre in genres" :key="genre.id" :value="genre.name">
          {{ genre.name }}
        </option>
      </select>
      <select
        v-model="typeFilter"
        class="h-11 rounded-xl border border-border bg-input px-4 text-sm outline-none transition focus:border-primary"
        @change="applyFilters"
      >
        <option value="">Tất cả loại</option>
        <option value="movie">Phim lẻ</option>
        <option value="series">Phim bộ</option>
      </select>
      <select
        v-model="featuredFilter"
        class="h-11 rounded-xl border border-border bg-input px-4 text-sm outline-none transition focus:border-primary"
        @change="applyFilters"
      >
        <option value="">Nổi bật: tất cả</option>
        <option value="true">Chỉ nổi bật</option>
        <option value="false">Không nổi bật</option>
      </select>
    </div>

    <p
      v-if="notice"
      class="rounded-2xl bg-primary/10 px-4 py-3 text-sm font-semibold text-primary"
    >
      {{ notice }}
    </p>
    <p
      v-if="errorMessage"
      class="rounded-2xl bg-destructive/10 px-4 py-3 text-sm text-destructive"
    >
      {{ errorMessage }}
    </p>

    <div
      class="overflow-hidden rounded-2xl border border-white/10 bg-surface-container"
    >
      <div class="overflow-x-auto">
        <table class="w-full min-w-200 text-left text-sm">
          <thead
            class="border-b border-white/10 text-xs uppercase text-muted-foreground"
          >
            <tr>
              <th class="px-4 py-3 font-semibold">Phim</th>
              <th class="px-4 py-3 font-semibold">Thể loại</th>
              <th class="px-4 py-3 font-semibold">Năm</th>
              <th class="px-4 py-3 font-semibold">Loại</th>
              <th class="px-4 py-3 font-semibold">Tập</th>
              <th class="px-4 py-3 text-right font-semibold">Thao tác</th>
            </tr>
          </thead>
          <tbody class="divide-y divide-white/5">
            <tr v-if="pending && !result">
              <td
                colspan="6"
                class="px-4 py-8 text-center text-muted-foreground"
              >
                Đang tải…
              </td>
            </tr>
            <tr v-else-if="!result?.items.length">
              <td
                colspan="6"
                class="px-4 py-8 text-center text-muted-foreground"
              >
                Không có phim nào khớp bộ lọc.
              </td>
            </tr>
            <tr
              v-for="item in result?.items ?? []"
              :key="item.id"
              class="transition hover:bg-white/5"
            >
              <td class="px-4 py-3">
                <div class="flex items-center gap-3">
                  <img
                    :src="item.posterUrl"
                    :alt="item.vietnameseTitle"
                    loading="lazy"
                    class="h-14 w-10 shrink-0 rounded-lg object-cover"
                  />
                  <div class="min-w-0">
                    <p class="truncate font-semibold">
                      {{ item.vietnameseTitle }}
                    </p>
                    <p class="truncate text-xs text-muted-foreground">
                      {{ item.slug }}
                    </p>
                  </div>
                </div>
              </td>
              <td class="px-4 py-3 text-muted-foreground">{{ item.genre }}</td>
              <td class="px-4 py-3 text-muted-foreground">{{ item.year }}</td>
              <td class="px-4 py-3">
                <Badge variant="outline">
                  {{ item.type === "series" ? "Phim bộ" : "Phim lẻ" }}
                </Badge>
              </td>
              <td class="px-4 py-3 text-muted-foreground">
                {{ item.episodeCount }}
              </td>
              <td class="px-4 py-3">
                <div class="flex items-center justify-end gap-2">
                  <Button
                    size="icon-xs"
                    :variant="item.featured ? 'default' : 'outline'"
                    :aria-pressed="item.featured"
                    :disabled="featuredPending.has(item.slug)"
                    :title="item.featured ? 'Bỏ nổi bật' : 'Đánh dấu nổi bật'"
                    @click="toggleFeatured(item)"
                  >
                    <Star />
                  </Button>
                  <Button
                    size="icon-xs"
                    variant="outline"
                    title="Sửa"
                    @click="openEditor(item)"
                  >
                    <Pencil />
                  </Button>
                  <Button
                    size="icon-xs"
                    variant="destructive"
                    title="Xoá"
                    @click="deleteTarget = item"
                  >
                    <Trash2 />
                  </Button>
                </div>
              </td>
            </tr>
          </tbody>
        </table>
      </div>

      <AdminPagination
        v-if="result"
        :page="result.page"
        :page-count="result.pageCount"
        :total="result.total"
        :pending="pending"
        @change="changePage"
      />
    </div>

    <!-- Editor -->
    <AdminModal
      v-if="editing && form"
      :label="messages.admin.titles"
      panel-class="max-h-[90vh] max-w-3xl"
      @close="closeEditor"
    >
      <div>
        <div class="flex items-start justify-between gap-4">
          <div>
            <h2 class="font-display text-xl font-bold">
              {{ editing.vietnameseTitle }}
            </h2>
            <p class="mt-1 text-xs text-muted-foreground">
              {{ editing.slug }} ·
              {{ editing.viewCount.toLocaleString("vi-VN") }} lượt xem ·
              {{ editing.reviewCount }} đánh giá
            </p>
          </div>
          <Button size="sm" variant="ghost" @click="closeEditor">{{
            messages.common.close
          }}</Button>
        </div>

        <div class="mt-6 grid gap-4 sm:grid-cols-2">
          <label class="grid gap-2 text-sm font-semibold">
            {{ messages.admin.vietnameseName }}
            <input
              v-model="form.vietnameseTitle"
              class="h-11 rounded-xl border border-border bg-input px-4 font-normal outline-none focus:border-primary"
            />
          </label>
          <label class="grid gap-2 text-sm font-semibold">
            {{ messages.admin.englishName }}
            <input
              v-model="form.englishTitle"
              class="h-11 rounded-xl border border-border bg-input px-4 font-normal outline-none focus:border-primary"
            />
          </label>
          <label class="grid gap-2 text-sm font-semibold">
            {{ messages.common.genres }}
            <input
              v-model="form.genre"
              list="admin-genre-options"
              class="h-11 rounded-xl border border-border bg-input px-4 font-normal outline-none focus:border-primary"
            />
          </label>
          <label class="grid gap-2 text-sm font-semibold">
            {{ messages.admin.type }}
            <select
              v-model="form.type"
              class="h-11 rounded-xl border border-border bg-input px-4 font-normal outline-none focus:border-primary"
            >
              <option value="movie">Phim lẻ</option>
              <option value="series">Phim bộ</option>
            </select>
          </label>
          <label class="grid gap-2 text-sm font-semibold">
            {{ messages.admin.year }}
            <input
              v-model.number="form.year"
              type="number"
              min="1888"
              max="2100"
              class="h-11 rounded-xl border border-border bg-input px-4 font-normal outline-none focus:border-primary"
            />
          </label>
          <label class="grid gap-2 text-sm font-semibold">
            {{ messages.admin.runtime }}
            <input
              v-model.number="form.runtimeMinutes"
              type="number"
              min="0"
              class="h-11 rounded-xl border border-border bg-input px-4 font-normal outline-none focus:border-primary"
            />
          </label>
          <label class="grid gap-2 text-sm font-semibold sm:col-span-2">
            {{ messages.admin.posterUrl }}
            <input
              v-model="form.posterUrl"
              class="h-11 rounded-xl border border-border bg-input px-4 font-normal outline-none focus:border-primary"
            />
          </label>
          <label class="grid gap-2 text-sm font-semibold sm:col-span-2">
            {{ messages.admin.vietnameseSynopsis }}
            <textarea
              v-model="form.vietnameseSynopsis"
              rows="4"
              class="rounded-xl border border-border bg-input px-4 py-3 font-normal outline-none focus:border-primary"
            />
          </label>
          <label class="grid gap-2 text-sm font-semibold sm:col-span-2">
            {{ messages.admin.englishSynopsis }}
            <textarea
              v-model="form.englishSynopsis"
              rows="4"
              class="rounded-xl border border-border bg-input px-4 py-3 font-normal outline-none focus:border-primary"
            />
          </label>
          <label
            class="flex cursor-pointer items-center gap-3 rounded-xl border border-border bg-input px-4 py-3 text-sm font-semibold sm:col-span-2"
          >
            <input
              v-model="form.featured"
              type="checkbox"
              class="size-4 accent-primary"
            />
            {{ messages.admin.featured }}
          </label>
        </div>

        <datalist id="admin-genre-options">
          <option v-for="genre in genres" :key="genre.id" :value="genre.name" />
        </datalist>

        <p
          v-if="formError"
          class="mt-4 rounded-xl bg-destructive/10 px-4 py-3 text-sm text-destructive"
        >
          {{ formError }}
        </p>

        <div class="mt-6 flex justify-end gap-2">
          <Button variant="outline" @click="closeEditor">{{
            messages.common.cancel
          }}</Button>
          <Button :disabled="isSaving" @click="saveTitle">
            {{ isSaving ? messages.common.saving : messages.common.save }}
          </Button>
        </div>
      </div>
    </AdminModal>

    <!-- Delete confirmation -->
    <AdminModal
      v-if="deleteTarget"
      alert
      label="Xác nhận xoá phim"
      @close="deleteTarget = null"
    >
      <div>
        <h2 class="font-display text-lg font-bold">Xoá phim này?</h2>
        <p class="mt-3 text-sm text-muted-foreground">
          <strong class="text-foreground">{{
            deleteTarget.vietnameseTitle
          }}</strong>
          cùng toàn bộ tập phim, lượt xem, đánh giá và lịch sử xem liên quan sẽ
          bị xoá vĩnh viễn.
        </p>
        <div class="mt-6 flex justify-end gap-3">
          <Button variant="outline" size="sm" @click="deleteTarget = null">
            Huỷ
          </Button>
          <Button
            variant="destructive"
            size="sm"
            :disabled="isDeleting"
            @click="confirmDelete"
          >
            {{ isDeleting ? "Đang xoá…" : "Xoá vĩnh viễn" }}
          </Button>
        </div>
      </div>
    </AdminModal>
  </div>
</template>
