import { en } from './en';
import { zh } from './zh';
import { ko } from './ko';

const preference = 'portal.language';
export type Language = 'ja' | 'ko' | 'en' | 'zh';
export type Message = keyof typeof ko;
const catalogs: Record<Language, Partial<Record<Message,string>>> = { ja:{}, ko, en, zh };

function supported(value:string|null):value is Language {
  return value!==null && Object.hasOwn(catalogs,value);
}

export function preferredLanguage(saved:string|null, browser:string):Language {
  const base=browser.toLowerCase().split('-')[0];
  return supported(saved) ? saved : supported(base) ? base : 'ja';
}

function readPreference():string|null {
  try {return localStorage.getItem(preference);} catch {return null;}
}

export const language = preferredLanguage(readPreference(), navigator.language);
export const locale = ({ko:'ko-KR',ja:'ja-JP',en:'en-US',zh:'zh-CN'})[language];
document.documentElement.lang=language==='zh'?'zh-Hans':language;

export function t(key:Message):string {
  return catalogs[language][key] ?? key;
}

// Menu labels originate from the database. Preserve unknown custom labels.
export function menuLabel(label:string):string {
  return Object.hasOwn(ko,label) ? t(label as Message) : label;
}

export function changeLanguage(select:HTMLSelectElement):boolean {
  const requested=select.value;
  select.value=language;
  if(requested===language || !supported(requested)) return true;
  if(document.querySelector('form.ng-dirty') &&
     !window.confirm(t('言語を変更すると未保存の入力内容は失われます。変更しますか？'))) return true;
  try {localStorage.setItem(preference,requested);} catch {return false;}
  // Recreate the route in the selected locale without clearing the session.
  window.location.reload();
  return true;
}
