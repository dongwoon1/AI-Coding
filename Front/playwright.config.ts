import {defineConfig} from '@playwright/test';

export default defineConfig({
 testDir:'./e2e',timeout:60000,expect:{timeout:10000},
 workers:1, use:{actionTimeout:10000,baseURL:'http://127.0.0.1:15184',channel:'msedge',
 locale:'ja-JP',timezoneId:'Asia/Tokyo',viewport:{width:1440,height:960},trace:'off',screenshot:'off'}
});
