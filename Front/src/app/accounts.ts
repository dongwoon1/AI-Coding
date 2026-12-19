import {ListState,ListControls,RemoveRecord} from './list-controls';
import { t } from './i18n';
import { DatePipe } from '@angular/common';
import { Component, inject, signal } from '@angular/core';
import { HttpClient, httpResource } from '@angular/common/http';
import { RouterLink } from '@angular/router';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { Session } from './session';

interface Account { login:string;employee:string;name:string;admin:boolean;enabled:boolean;configured:boolean; pending:boolean; }

@Component({
 selector:'portal-accounts',
 imports:[ListControls,RemoveRecord,DatePipe,ReactiveFormsModule,RouterLink,MatButtonModule,MatInputModule,MatFormFieldModule],
 templateUrl:'./accounts.html'
})
export class Accounts {
 readonly t=t;
 readonly eventState=new ListState();
 readonly listState=new ListState();
 private readonly http=inject(HttpClient);
 readonly session=inject(Session);
 private readonly fb=inject(FormBuilder).nonNullable;
 private readonly rules=[Validators.required,Validators.minLength(12),Validators.maxLength(128)];
 readonly accounts=httpResource<Account[]>(()=>this.session.profile.value()?.admin?'/api/accounts':undefined);
 readonly history=signal(false);
 readonly events=httpResource<{id:number;login:string;actor:string;action:string;occurred:string}[]>(()=>
    this.history() && this.session.profile.value()?.admin?'/api/accounts/events':undefined);
 readonly actions:Record<string,string>={created:t('新規登録'),temporary:t('仮パスワード発行'),provisioned:t('ローカル設定'),changed:t('パスワード変更'),enabled:t('有効化'),disabled:t('無効化')};
 readonly target=signal('');
 readonly temporary=this.fb.group({current:['',this.rules],password:['',this.rules]});
 select(login:string){
   this.temporary.reset(); this.create.reset(); this.creating.set(false);
   this.target.set(login); this.error.set(''); this.message.set('');
 }
 issue(){
   if(this.temporary.invalid||!this.target()||this.busy())return;
   const login=this.target();
   if(!confirm(login+' ' + t('に仮パスワードを発行しますか？現在のログインは無効になります。')))return;
   this.save('PUT','accounts/'+encodeURIComponent(login)+'/temporary',this.temporary.getRawValue(),()=>{
     this.select('');this.accounts.reload();this.message.set(login+' ' + t('に仮パスワードを発行しました。有効・無効の状態は変更されません。'));
   });
 }
 readonly create=this.fb.group({
   login:['',[Validators.required,Validators.pattern(/^[A-Za-z0-9._-]{2,64}$/)]],
   employee:['',Validators.required],password:['',this.rules]
 });
 readonly change=this.fb.group({current:['',this.rules],password:['',this.rules],confirm:['',this.rules]});
 readonly busy=signal(false);
 readonly error=signal('');
 readonly message=signal('');
 readonly creating=signal(false);
 private save(method:string,path:string,body:object,done:()=>void){
    if(this.busy()) return;
    this.busy.set(true);this.error.set('');this.message.set('');
    this.http.request(method,'/api/'+path,{body}).subscribe({
      next:()=>{this.busy.set(false);this.events.reload();done();},
      error:e=>{this.busy.set(false);this.temporary.controls.current.reset();this.change.controls.current.reset();this.error.set(e.status===409?t('登録済みです。IDと社員コードをご確認ください。'):
      e.status===429?t('しばらく待ってから再試行してください。'):t('変更できません。入力内容と権限を確認してください。'));}
    });
 }
 add(){
   if(this.create.invalid) return;
   this.save('POST','accounts',this.create.getRawValue(),()=>{
     this.accounts.reload();this.create.reset();this.creating.set(false);this.message.set(t('アカウントを登録しました。'));
   });
 }
 toggle(account:Account){
   if(!confirm(account.login+' ' + t('を')+(account.enabled?t('無効'):t('有効'))+t('にしますか？')))return;
   this.save('PUT','accounts/'+encodeURIComponent(account.login)+'/enabled',{enabled:!account.enabled},()=>{
      this.accounts.reload();this.message.set(t('アカウントの状態を変更しました。'));
   });
 }
 update(){
   if(this.change.invalid)return;
   const {current,password,confirm}=this.change.getRawValue();
   if(password!==confirm||password===current){this.error.set(t('現在とは異なるパスワードを確認欄と同じ内容で入力してください。'));return;}
   this.save('PUT','password',{current,password},()=>{this.change.reset();this.session.profile.reload();});
 }
}
