import {preferredLanguage} from './i18n';
import {ko} from './ko';

it('prefers saved language and handles Korean browser locales',()=>{
 expect(preferredLanguage('ja','ko-KR')).toBe('ja');
 expect(preferredLanguage('ko','ja-JP')).toBe('ko');
 expect(preferredLanguage(null,'ko-KR')).toBe('ko');
 expect(preferredLanguage('unknown','ja-JP')).toBe('ja');
});
it('has a Korean translation for each catalog entry',()=>{
 for(const value of Object.values(ko)){
   expect(value.trim()).not.toBe('');
   expect(value).not.toMatch(/[ぁ-ヿ一-龯]/);
 }
});
