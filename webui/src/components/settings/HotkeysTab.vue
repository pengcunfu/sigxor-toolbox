<script setup lang="ts">
import { computed } from 'vue'
import HotkeyInput from './HotkeyInput.vue'
import { useSettingsStore } from '@/stores/settings'
import { useSigXorSettingsStore } from '@/stores/sigxorSettings'

const settings = useSettingsStore()
const sigxor = useSigXorSettingsStore()

const config = computed(() => settings.config)
const sx = computed(() => sigxor.settings)

const captureOptions = [
  { value: 'alt', label: 'Alt + `' },
  { value: 'ctrl', label: 'Ctrl + `' },
  { value: 'ctrl+shift', label: 'Ctrl + Shift + `' },
  { value: 'win', label: 'Win + `' },
]

const captureHint = computed(() => {
  if (!sx.value) return ''
  if (sx.value.capture.allowBareBacktick) return '当前截屏快捷键：`（无修饰）'
  const modifier = captureOptions.find((item) => item.value === sx.value!.capture.modifier)?.label ?? 'Alt + `'
  return `当前截屏快捷键：${modifier}`
})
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

    <el-card v-if="sx" shadow="never" class="settings-card">
      <template #header><span>区域截屏</span></template>
      <el-form label-width="170px" label-position="left">
        <el-form-item label="启用区域截屏">
          <el-switch v-model="sx.capture.enabled" />
        </el-form-item>

        <el-form-item label="区域截屏修饰键">
          <el-select v-model="sx.capture.modifier" style="width: 260px" :disabled="!sx.capture.enabled">
            <el-option
              v-for="option in captureOptions"
              :key="option.value"
              :value="option.value"
              :label="option.label"
            />
          </el-select>
        </el-form-item>

        <el-form-item label="无修饰反引号">
          <div class="field-row">
            <el-switch v-model="sx.capture.allowBareBacktick" :disabled="!sx.capture.enabled" />
            <span class="field-hint">兼容笔记本 Fn + `，与其它程序的单键快捷键冲突时请关闭</span>
          </div>
        </el-form-item>

        <el-form-item label="当前组合">
          <span class="field-hint">{{ captureHint }}</span>
        </el-form-item>
      </el-form>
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
