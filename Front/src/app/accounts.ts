import { Component, inject, signal } from '@angular/core';
import { HttpClient, httpResource } from '@angular/common/http';
import { RouterLink } from '@angular/router';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { Session } from './session';

interface Account { login:string;employee:string;name:string;admin:boolean;enabled:boolean;configured:boolean; }

@Component({
 imports:[ReactiveFormsModule,RouterLink,MatButtonModule,MatInputModule,MatFormFieldModule],
 templateUrl:'./accounts.html'
})
export class Accounts {
 private readonly http=inject(HttpClient);
 readonly session=inject(Session);
 private readonly fb=inject(FormBuilder).nonNullable;
 private readonly rules=[Validators.required,Validators.minLength(12),Validators.maxLength(128)];
 readonly accounts=httpResource<Account[]>(()=>this.session.profile.value()?.admin?'/api/accounts':undefined);
 readonly create=this.fb.group({
   login:['',[Validators.required,Validators.pattern(/^[A-Za-z0-9._-]{2,64}$/)]],
   employee:['',Validators.required],password:['',this.rules]
 });
 readonly change=this.fb.group({current:['',this.rules],password:['',this.rules]});
 readonly busy=signal(false);
 readonly error=signal('');
 readonly message=signal('');
 readonly creating=signal(false);
 private save(method:string,path:string,body:object,done:()=>void){
    if(this.busy()) return;
    this.busy.set(true);this.error.set('');this.message.set('');
    this.http.request(method,'/api/'+path,{body}).subscribe({
      next:()=>{this.busy.set(false);done();},
      error:e=>{this.busy.set(false);this.error.set(e.status===409?'登録済みです。IDと社員コードをご確認ください。':
      e.status===429?'しばらく待ってから再試行してください。':'変更できません。入力内容と権限を確認してください。');}
    });
 }
 add(){
   if(this.create.invalid) return;
   this.save('POST','accounts',this.create.getRawValue(),()=>{
     this.accounts.reload();this.create.reset();this.creating.set(false);this.message.set('アカウントを登録しました。');
   });
 }
 toggle(account:Account){
   if(!confirm(account.login+' を'+(account.enabled?'無効':'有効')+'にしますか？'))return;
   this.save('PUT','accounts/'+encodeURIComponent(account.login)+'/enabled',{enabled:!account.enabled},()=>{
      this.accounts.reload();this.message.set('アカウントの状態を変更しました。');
   });
 }
 update(){
   if(this.change.invalid)return;
   this.save('PUT','password',this.change.getRawValue(),()=>{this.change.reset();this.session.profile.reload();});
 }
}
