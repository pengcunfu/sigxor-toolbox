<script setup lang="ts">
import { computed, onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { ElMessage } from 'element-plus'
import { rpc } from '@/bridge/rpc'
import type { CatalogGroup, CatalogItem } from '@/bridge/contracts'
import { useCatalogStore } from '@/stores/catalog'

const router = useRouter()
const route = useRoute()
const catalog = useCatalogStore()

const menuRoot = ref<HTMLElement | null>(null)
const openGroup = ref<string | null>(null)
const openCategory = ref<string | null>(null)

/** 主菜单里放三个工具分组：实用工具、系统维护、系统工具。 */
const menuGroups = computed(() =>
  catalog.groups.filter(group => group.inMenu && group.categories.length > 0),
)

/** 主页放在工具菜单之前，当前路由高亮。 */
const activeHome = computed(() => route.path === '/')

/** 当前路由命中某个菜单项时，对应的顶栏菜单保持高亮。 */
const activeGroup = computed(() => {
  for (const group of menuGroups.value) {
    for (const category of group.categories) {
      if (category.items.some(item => item.route && item.route === route.path))
        return group.id
    }
  }
  return ''
})

/** 语音输入是独立一级菜单，直接进入工具页。 */
const activeVoice = computed(() => route.path === '/tools/voice-input')

/** 开发环境 / 熔岩环境作为一级菜单放在工具菜单之后，当前路由高亮。 */
const activeWorkspace = computed(() => (route.path === '/devenv' || route.path === '/lava' ? route.path : ''))

function categoryKey(group: CatalogGroup, index: number) {
  return `${group.id}:${index}`
}

function closeMenu() {
  openGroup.value = null
  openCategory.value = null
}

function toggleGroup(id: string) {
  if (openGroup.value === id) {
    closeMenu()
    return
  }
  openGroup.value = id
  openCategory.value = null
}

function switchGroupOnHover(id: string) {
  if (openGroup.value === null || openGroup.value === id)
    return
  openGroup.value = id
  openCategory.value = null
}

function openCategoryOnHover(key: string) {
  openCategory.value = key
}

function openCategoryOnClick(key: string) {
  openCategory.value = key
}

function onGroupLeave(id: string) {
  if (openGroup.value === id)
    openCategory.value = null
}

async function runItem(item: CatalogItem) {
  closeMenu()
  try {
    if (item.action === 'route' && item.route) {
      await router.push(item.route)
      return
    }

    if (item.action === 'system') {
      const result = await rpc.invoke('system.run', { key: item.id })
      result.ok ? ElMessage.success(result.message || `已运行 ${item.title}`) : ElMessage.warning(result.message)
      return
    }

    if (item.action === 'translator') {
      await rpc.invoke('translator.open', { text: '' })
      return
    }

    if (item.action === 'aichat') {
      await rpc.invoke('aichat.open', {})
      return
    }

    if (item.action === 'clipboard') {
      await rpc.invoke('clipboard.open')
      return
    }

    if (item.action === 'tool') {
      const result = await rpc.invoke('tool.open', { id: item.id })
      if (result.ok) {
        ElMessage.success(result.message || `已打开 ${item.title}`)
      } else {
        ElMessage.info(`${item.title} 尚未迁移，先打开占位页`)
        await router.push(`/tools/${item.id}`)
      }
      return
    }

    await router.push(`/tools/${item.id}`)
  } catch (error) {
    ElMessage.error(error instanceof Error ? error.message : String(error))
  }
}

function onDocumentPointerDown(event: PointerEvent) {
  if (openGroup.value === null)
    return
  if (menuRoot.value && event.target instanceof Node && menuRoot.value.contains(event.target))
    return
  closeMenu()
}

function onKeydown(event: KeyboardEvent) {
  if (event.key === 'Escape' && openGroup.value !== null) {
    event.preventDefault()
    closeMenu()
  }
}

watch(() => route.path, closeMenu)

onMounted(() => {
  document.addEventListener('pointerdown', onDocumentPointerDown, true)
  window.addEventListener('keydown', onKeydown, true)
  window.addEventListener('blur', closeMenu)
})

onBeforeUnmount(() => {
  document.removeEventListener('pointerdown', onDocumentPointerDown, true)
  window.removeEventListener('keydown', onKeydown, true)
  window.removeEventListener('blur', closeMenu)
})
</script>

<template>
  <nav
    ref="menuRoot"
    class="menu-bar"
    :data-menu-open="openGroup ? 'true' : undefined"
    data-testid="menu-bar"
  >
    <button
      class="menu-title"
      :class="{ active: activeHome }"
      type="button"
      data-testid="menu-home"
      @click="router.push('/')"
    >
      主页
    </button>

    <div
      v-for="group in menuGroups"
      :key="group.id"
      class="menu-entry"
      @mouseleave="onGroupLeave(group.id)"
    >
      <button
        class="menu-title menu-trigger"
        :class="{ active: activeGroup === group.id, open: openGroup === group.id }"
        type="button"
        :aria-haspopup="true"
        :aria-expanded="openGroup === group.id"
        :data-menu-group="group.id"
        :data-testid="`menu-group-${group.id}`"
        @click="toggleGroup(group.id)"
        @mouseenter="switchGroupOnHover(group.id)"
      >
        {{ group.title }}
        <svg class="chevron" viewBox="0 0 10 10" aria-hidden="true">
          <path d="M2 3.5 5 6.5 8 3.5" fill="none" stroke="currentColor" stroke-width="1.3" stroke-linecap="round" stroke-linejoin="round" />
        </svg>
      </button>

      <div
        v-if="openGroup === group.id"
        class="menu-popup"
        role="menu"
        data-menu-popup
        :data-testid="`menu-popup-${group.id}`"
      >
        <div
          v-for="(category, index) in group.categories"
          :key="category.name"
          class="menu-category"
          @mouseenter="openCategoryOnHover(categoryKey(group, index))"
        >
          <button
            class="menu-row"
            :class="{ open: openCategory === categoryKey(group, index) }"
            type="button"
            role="menuitem"
            aria-haspopup="true"
            :aria-expanded="openCategory === categoryKey(group, index)"
            :data-testid="`menu-category-${group.id}-${index}`"
            @click="openCategoryOnClick(categoryKey(group, index))"
          >
            <span class="menu-row-label">{{ category.name }}</span>
            <svg class="submenu-arrow" viewBox="0 0 10 10" aria-hidden="true">
              <path d="M3.5 2 6.5 5 3.5 8" fill="none" stroke="currentColor" stroke-width="1.3" stroke-linecap="round" stroke-linejoin="round" />
            </svg>
          </button>

          <div
            v-if="openCategory === categoryKey(group, index)"
            class="menu-popup menu-flyout"
            role="menu"
            data-menu-submenu
            :data-testid="`menu-submenu-${group.id}-${index}`"
          >
            <button
              v-for="item in category.items"
              :key="item.id"
              class="menu-row menu-item"
              type="button"
              role="menuitem"
              :title="item.description"
              :data-testid="`menu-item-${group.id}-${item.id}`"
              @click="runItem(item)"
            >
              <span class="menu-item-icon" :style="{ color: item.color }">
                <img v-if="item.iconUrl" :src="item.iconUrl" alt="">
                <span v-else class="menu-item-glyph">{{ item.glyph || '•' }}</span>
              </span>
              <span class="menu-row-label">{{ item.title }}</span>
            </button>
          </div>
        </div>
      </div>
    </div>

    <button
      class="menu-title"
      :class="{ active: activeVoice }"
      type="button"
      data-testid="menu-voice-input"
      @click="router.push('/tools/voice-input')"
    >
      语音输入
    </button>

    <button
      class="menu-title"
      :class="{ active: activeWorkspace === '/devenv' }"
      type="button"
      data-testid="menu-devenv"
      @click="router.push('/devenv')"
    >
      开发环境
    </button>
    <button
      class="menu-title"
      :class="{ active: activeWorkspace === '/lava' }"
      type="button"
      data-testid="menu-lava"
      @click="router.push('/lava')"
    >
      熔岩环境
    </button>
    <button class="menu-title" type="button" data-testid="menu-settings" @click="router.push('/settings')">
      设置
    </button>
    <button class="menu-title" type="button" data-testid="menu-help" @click="router.push('/about')">
      帮助
    </button>
  </nav>
</template>

<style scoped>
.menu-bar {
  position: relative;
  z-index: 20;
  display: flex;
  flex-wrap: nowrap;
  align-items: center;
  gap: 2px;
  height: 38px;
  padding: 0 10px;
  border-bottom: 1px solid var(--border);
  background: var(--surface);
  user-select: none;
}

.menu-entry {
  position: relative;
  display: flex;
  align-items: center;
  height: 100%;
}

.menu-title {
  display: inline-flex;
  align-items: center;
  gap: 4px;
  height: 28px;
  padding: 0 10px;
  border: 0;
  border-radius: 4px;
  background: transparent;
  color: var(--text);
  font: inherit;
  font-size: 13px;
  cursor: default;
}

.menu-title:hover,
.menu-title.open {
  background: var(--hover);
}

.menu-title.active {
  background: var(--accent-soft);
  color: var(--accent);
}

.chevron {
  width: 10px;
  height: 10px;
  margin-top: 1px;
  color: var(--text-secondary);
}

.menu-title.open .chevron,
.menu-title.active .chevron {
  color: currentColor;
}

.menu-popup {
  position: absolute;
  top: 100%;
  left: 0;
  z-index: 1000;
  min-width: 210px;
  max-width: 340px;
  padding: 4px;
  border: 1px solid var(--border-strong);
  border-radius: 8px;
  background: var(--surface);
  box-shadow: var(--shadow);
}

.menu-category {
  position: relative;
}

.menu-row {
  display: flex;
  align-items: center;
  gap: 8px;
  width: 100%;
  min-height: 30px;
  padding: 0 8px;
  border: 0;
  border-radius: 4px;
  background: transparent;
  color: var(--text);
  font: inherit;
  font-size: 13px;
  text-align: left;
  cursor: default;
}

.menu-row:hover,
.menu-row.open {
  background: var(--hover);
}

.menu-row-label {
  flex: 1;
  min-width: 0;
  overflow: hidden;
  text-overflow: ellipsis;
  white-space: nowrap;
}

.submenu-arrow {
  flex-shrink: 0;
  width: 10px;
  height: 10px;
  color: var(--text-secondary);
}

.menu-flyout {
  top: -4px;
  left: calc(100% - 2px);
  min-width: 220px;
  max-height: 62vh;
  overflow-y: auto;
}

.menu-item-icon {
  display: inline-flex;
  flex-shrink: 0;
  align-items: center;
  justify-content: center;
  width: 18px;
  height: 18px;
}

.menu-item-icon img {
  width: 16px;
  height: 16px;
  object-fit: contain;
}

.menu-item-glyph {
  font-family: 'Segoe MDL2 Assets', 'Segoe Fluent Icons', sans-serif;
  font-size: 14px;
  line-height: 1;
}
</style>
