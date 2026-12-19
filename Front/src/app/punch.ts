import { t } from './i18n';
import {Component,inject,output,signal} from '@angular/core';
import {DatePipe} from '@angular/common';
import {HttpClient,httpResource} from '@angular/common/http';
import {MatButtonModule} from '@angular/material/button';

@Component({
 selector:'portal-punch',
 imports:[DatePipe,MatButtonModule],
 template:`
 @if(current.error()){
   <p role="alert">{{ t('打刻状況を取得できません。') }}<button mat-button (click)="current.reload()">{{ t('再試行') }}</button></p>
 }@else if(current.hasValue()){
   @let active=current.value()[0];
   <div class="actions">
     <span class="tag" [class.idle]="!active">{{active?t('勤務中'):t('勤務外')}}</span>
     @if(active){<span class="muted">{{active.started|date:'MM/dd HH:mm':'+0900'}} {{ t('出勤') }}</span>}
     <button mat-flat-button [disabled]="busy()||current.isLoading()" (click)="punch(!!active)">{{active?t('退勤する'):t('出勤する')}}</button>
   </div>
 }@else{<p role="status">{{ t('打刻状況を確認中…') }}</p>}
 @if(error()){<p role="alert">{{error()}}</p>}
 @if(receipt();as r){<p role="status" class="muted">{{r.stamp|date:'HH:mm:ss':'+0900'}} {{ t('に') }}{{r.end?t('退勤'):t('出勤')}}{{ t('を記録しました。') }}</p>}
 `
})
export class Punch {
 readonly t=t;
 private readonly http=inject(HttpClient);
 readonly current=httpResource<{started:string}[]>(()=>'/api/attendance/current');
 readonly busy=signal(false);
 readonly error=signal('');
 readonly receipt=signal<{stamp:string,end:boolean}|null>(null);
 readonly recorded=output<void>();
 punch(end:boolean){
   if(this.busy()||!confirm((end?t('退勤'):t('出勤'))+t('を記録しますか？')))return;
   this.busy.set(true);this.error.set('');this.receipt.set(null);
   this.http.post<{stamp:string}>('/api/attendance/'+(end?'end':'start'),{}).subscribe({
     next:r=>{this.busy.set(false);this.receipt.set({stamp:r.stamp,end});this.current.reload();this.recorded.emit();},
     error:()=>{this.busy.set(false);this.current.reload();this.error.set(t('打刻できませんでした。現在の状態をご確認ください。'));}
   });
 }
}
