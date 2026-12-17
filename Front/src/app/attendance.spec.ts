import {duration} from './attendance';
it('formats monthly totals without wrapping at 24 hours',()=>{
 expect(duration(59)).toBe('0時間 00分');
 expect(duration(160*3600+125)).toBe('160時間 02分');
});
