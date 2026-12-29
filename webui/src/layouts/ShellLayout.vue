<script setup lang="ts">
import { useRoute } from 'vue-router'
import MenuBar from '@/components/chrome/MenuBar.vue'
import StatusBar from '@/components/chrome/StatusBar.vue'
import { useAppStore } from '@/stores/app'

const app = useAppStore()
const route = useRoute()
</script>

<template>
  <div class="shell" :data-app-ready="app.ready">
    <MenuBar />
    <main class="shell-content">
      <el-alert
        v-if="app.error"
        class="shell-error"
        :title="app.error"
        type="error"
        show-icon
        :closable="false"
      />
      <router-view v-slot="{ Component }">
        <keep-alive>
          <component :is="Component" :key="route.path" />
        </keep-alive>
      </router-view>
    </main>
    <StatusBar />
  </div>
</template>

<style scoped>
.shell {
  display: flex;
  flex-direction: column;
  height: 100vh;
  min-height: 0;
  background: var(--app-bg);
  color: var(--text);
}

.shell-content {
  flex: 1;
  min-height: 0;
  overflow: auto;
  padding: 18px 22px 22px;
}

.shell-error {
  margin-bottom: 14px;
}
</style>
