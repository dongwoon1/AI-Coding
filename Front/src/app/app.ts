import {MatMenu,MatMenuTrigger,MatMenuItem} from '@angular/material/menu';
import { t, language, changeLanguage } from './i18n';
import { Accounts } from './accounts';
import {Login} from './login';
import { Navigator } from './navigator';
import {sections} from './sections';
import { Component, inject, signal } from '@angular/core';
import { Router, RouterLink, RouterOutlet } from '@angular/router';
import { HttpClient } from '@angular/common/http';
import { Session } from './session';

@Component({
 selector: 'app-root',
 imports: [MatMenu,MatMenuTrigger,MatMenuItem,Accounts,Navigator,RouterOutlet, RouterLink, Login],
 templateUrl: './app.html',
 styleUrl: './app.css',host:{'(window:keydown)':'shortcut($event)'}
})
export class App {
 readonly t=t;
 readonly sections=sections;
 readonly language=language;
 // Display hint for the local demo launcher only. The server isolates the data.
 readonly demoNotice=location.hostname==='127.0.0.1' && location.port==='5185'
   ? {ko:'데모 환경입니다. 실제 개인정보를 입력하지 마세요.',ja:'デモ環境です。実際の個人情報は入力しないでください。',en:'Demo workspace. Use fictional data only.',zh:'演示环境。请勿输入真实个人信息。'}[language]
   : '';
 switchLanguage(select:HTMLSelectElement){
    if(!changeLanguage(select))this.error.set(t('言語設定を保存できませんでした。'));
 }
 readonly session = inject(Session);
 private readonly http = inject(HttpClient);
 private readonly router = inject(Router);
 readonly searchOpen=signal(false);
 shortcut(e:KeyboardEvent){
   if(e.key!=='/'||e.altKey||e.ctrlKey||e.metaKey||this.searchOpen()||!this.session.profile.hasValue()||!this.session.profile.value()||this.session.profile.value()?.pending)return;
   const target=e.target;
   if(target instanceof HTMLElement && (target.isContentEditable||target.matches('input,textarea,select')))return;
   e.preventDefault();this.searchOpen.set(true);
 }
 readonly error=signal('');
 logout(){
    this.http.post('/api/logout',{}).subscribe({
      next:()=>{this.error.set('');this.session.profile.reload();void this.router.navigateByUrl('/');},
      error:()=>this.error.set(t('ログアウトできませんでした。もう一度お試しください。'))
    });
 }
}
