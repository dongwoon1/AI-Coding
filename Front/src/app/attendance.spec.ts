import {t} from './i18n';
import {duration} from './attendance';
it('formats monthly totals without wrapping at 24 hours',()=>{
 expect(duration(59)).toBe('0'+t('時間')+' 00'+t('分'));
 expect(duration(160*3600+125)).toBe('160'+t('時間')+' 02'+t('分'));
});
