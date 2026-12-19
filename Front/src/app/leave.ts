import {CalendarButton} from './calendar-button';
import {ListState,ListControls,RemoveRecord} from './list-controls';
import {MatSelectModule} from '@angular/material/select';
import { t } from './i18n';
import {Component,inject,signal} from '@angular/core';
import {DatePipe} from '@angular/common';
import {HttpClient,httpResource} from '@angular/common/http';
import {RouterLink} from '@angular/router';
import {FormBuilder,ReactiveFormsModule,Validators} from '@angular/forms';
import {MatButtonModule} from '@angular/material/button';
import {MatFormFieldModule} from '@angular/material/form-field';
import {MatInputModule} from '@angular/material/input';
import {Session} from './session';
import {tokyoDate} from './dates';

interface LeaveRequest {
 id:string;employee:string;name:string;submitted:string;category:string;starts:string;ends:string;
 note:string;status:string;approver:string|null;reviewed:string|null;comment:string|null;total:number;
}
@Component({
 imports:[CalendarButton,ListControls,RemoveRecord,MatSelectModule,RouterLink,DatePipe,ReactiveFormsModule,MatButtonModule,MatInputModule,MatFormFieldModule],
 templateUrl:'./leave.html',styles:['.note{overflow-wrap:anywhere;white-space:pre-wrap} [aria-pressed=true]{background:#d9f1ea}']
})
export class LeavePage {
 readonly t=t;
 readonly listState=new ListState();
 readonly session=inject(Session);
 private readonly fb=inject(FormBuilder).nonNullable;
 private readonly http=inject(HttpClient);
 readonly page=this.listState.page;
 readonly review=signal(this.session.external);
 readonly status=signal('all');
 readonly filters=this.fb.control('all');
 readonly rows=httpResource<LeaveRequest[]>(()=>'/api/leave?scope='+(this.review()?'review':'self')+'&status='+this.status()+'&page='+this.page()+this.listState.params());
 readonly states:Record<string,string>={pending:t('申請中'),approved:t('承認済み'),rejected:t('差戻し'),withdrawn:t('取下げ')};
 readonly categories:Record<string,string>={paid:t('有給休暇'),special:t('特別休暇'),other:t('その他')};
 readonly draft=this.fb.group({
   starts:[tokyoDate(),Validators.required],ends:[tokyoDate(),Validators.required],
   category:['paid',Validators.required],note:['',Validators.maxLength(500)]
 });
 readonly active=signal('');
 readonly comment=this.fb.control('',Validators.maxLength(500));
 readonly creating=signal(false);
 readonly busy=signal(false);
 readonly error=signal('');
 readonly message=signal('');
 private requestId='';
 changeScope(review:boolean){
   this.review.set(review);this.creating.set(false);this.filters.setValue(review?'pending':'all');
   this.apply();this.error.set('');this.message.set('');
 }
 apply(){
   this.active.set('');this.page.set(1);this.status.set(this.filters.value);this.rows.reload();
 }
 create(){
   this.creating.set(true);this.active.set('');this.draft.reset();this.message.set('');this.error.set('');
   this.requestId=crypto.randomUUID();
 }
 submit(){
   const value=this.draft.getRawValue();
   if(this.busy()||this.draft.invalid||value.ends<value.starts)return;
   if(!confirm(value.starts+' ～ '+value.ends+' ' + t('の休暇を申請しますか？')))return;
   this.busy.set(true);this.error.set('');
   this.http.post('/api/leave',{...value,id:this.requestId}).subscribe({
     next:()=>{this.busy.set(false);this.changeScope(false);this.message.set(t('休暇を申請しました。'));},
     error:e=>{this.busy.set(false);this.error.set(e.status===409?t('既存の申請と期間が重複しています。'):t('申請できません。入力内容を確認してください。'));}
   });
 }
 decide(row:LeaveRequest,status:'withdrawn'|'approved'|'rejected'){
   if(this.busy()||this.comment.invalid||(status==='rejected'&&!this.comment.value.trim()))return;
   if(!confirm(row.name+' · '+row.starts+' ～ '+row.ends+' ' + t('の申請を「')+this.states[status]+t('」にしますか？')))return;
   this.busy.set(true);this.error.set('');this.message.set('');
   this.http.put('/api/leave/'+row.id,{status,note:this.comment.value}).subscribe({
     next:()=>{this.busy.set(false);this.apply();this.message.set(t('申請を「')+this.states[status]+t('」に変更しました。'));},
     error:()=>{this.busy.set(false);this.error.set(t('変更できません。最新の申請状況をご確認ください。'));this.rows.reload();}
   });
 }
}
