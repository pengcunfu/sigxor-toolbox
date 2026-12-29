<script setup lang="ts">
import { computed } from 'vue'
import HotkeyInput from './HotkeyInput.vue'
import { useSettingsStore } from '@/stores/settings'

const settings = useSettingsStore()

const config = computed(() => settings.config)
</script>

<template>
  <div class="settings-tab" data-testid="settings-hotkeys-tab">
    <el-card v-if="config" shadow="never" class="settings-card">
      <template #header><span>全局热键</span></template>
      <el-alert
        type="info"
        :closable="false"
        show-icon
        title="点击「录制」后直接按下组合键，Esc 取消；快捷键至少包含 Ctrl、Alt、Win 之一。"
      />
      <div class="hotkey-list">
        <HotkeyInput v-model="config.showWindowHotkey" label="显示主窗口" />
      </div>
    </el-card>

  </div>
</template>

<style scoped>
.settings-tab {
  display: flex;
  flex-direction: column;
  gap: 14px;
}

.settings-card {
  border-radius: var(--radius);
}

.hotkey-list {
  display: flex;
  flex-wrap: wrap;
  gap: 16px;
  margin-top: 16px;
}

.field-row {
  display: flex;
  align-items: center;
  gap: 12px;
}

.field-hint {
  color: var(--text-muted);
  font-size: 12px;
}
</style>
