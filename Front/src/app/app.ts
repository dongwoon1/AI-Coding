import { t, language, changeLanguage } from './i18n';
import { Accounts } from './accounts';
import {Login} from './login';
import { Navigator } from './navigator';
import { Component, inject, signal } from '@angular/core';
import { Router, RouterLink, RouterOutlet } from '@angular/router';
import { HttpClient } from '@angular/common/http';
import { Session } from './session';

@Component({
 selector: 'app-root',
 imports: [Accounts,Navigator,RouterOutlet, RouterLink, Login],
 templateUrl: './app.html',
 styleUrl: './app.css',host:{'(window:keydown)':'shortcut($event)'}
})
export class App {
 readonly t=t;
 readonly language=language;
 switchLanguage(select:HTMLSelectElement){
    if(!changeLanguage(select))this.error.set(t('言語設定を保存できませんでした。'));
 }
 readonly session = inject(Session);
 private readonly http = inject(HttpClient);
 private readonly router = inject(Router);
 readonly menu=signal(false);
 shortcut(e:KeyboardEvent){
   if(e.key!=='/'||e.altKey||e.ctrlKey||e.metaKey||this.menu()||!this.session.profile.hasValue()||!this.session.profile.value()||this.session.profile.value()?.pending)return;
   const target=e.target;
   if(target instanceof HTMLElement && (target.isContentEditable||target.matches('input,textarea,select')))return;
   e.preventDefault();this.menu.set(true);
 }
 readonly error=signal('');
 logout(){
    this.http.post('/api/logout',{}).subscribe({
      next:()=>{this.error.set('');this.session.profile.reload();void this.router.navigateByUrl('/');},
      error:()=>this.error.set(t('ログアウトできませんでした。もう一度お試しください。'))
    });
 }
}
