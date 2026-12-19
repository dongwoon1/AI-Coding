import { t } from './i18n';
import {Component,inject,input,output,signal} from '@angular/core';
import {DatePipe} from '@angular/common';
import {HttpClient,httpResource} from '@angular/common/http';
import {FormBuilder,ReactiveFormsModule,Validators} from '@angular/forms';
import {MatButtonModule} from '@angular/material/button';
import {MatFormFieldModule} from '@angular/material/form-field';
import {MatInputModule} from '@angular/material/input';
import {Session} from './session';

interface Inspection {
 id:number;job:string;heat:string;verdict:'hold'|'pass';note:string;inspector:string;name:string;inspected:string;
}
@Component({
 selector:'portal-inspection',
 imports:[ReactiveFormsModule,DatePipe,MatButtonModule,MatInputModule,MatFormFieldModule],
 template:`
 <section class="panel">
   <div class="toolbar">
    <h2>{{ t('品質検査 ·') }} {{job()}}</h2>
    <button mat-button (click)="closed.emit()" [disabled]="busy()">{{ t('閉じる') }}</button>
   </div>
   @if(records.error()){
     <p role="alert">{{ t('履歴を読み込めません。') }}<button mat-button (click)="records.reload()">{{ t('再試行') }}</button></p>
   }@else if(records.hasValue()){
    @let history=records.value();
    @if(!completed() && session.profile.value()?.admin){
    <form [formGroup]="form" (ngSubmit)="inspect()">
     <div class="fields">
      <mat-form-field appearance="outline"><mat-label>{{ t('溶鋼番号（ヒート番号）') }}</mat-label><input matInput formControlName="heat" maxlength="48"></mat-form-field>
      <mat-form-field appearance="outline"><mat-label>{{ t('判定') }}</mat-label>
       <select matNativeControl formControlName="verdict"><option value="">{{ t('選択してください') }}</option><option value="hold">{{ t('保留') }}</option><option value="pass">{{ t('合格') }}</option></select>
      </mat-form-field>
     </div>
     <mat-form-field appearance="outline" style="width:100%"><mat-label>{{ t('検査内容・判定根拠') }}</mat-label><textarea matInput rows="3" formControlName="note" maxlength="1000"></textarea></mat-form-field>
     <p class="muted">{{ t('保留中は製造完了・入庫を登録できません。再検査は新しい記録として追加されます。') }}</p>
     <button mat-flat-button [disabled]="form.invalid||busy()||records.isLoading()">{{ t('検査結果を記録') }}</button>
    </form>
    }
    @if(error()){<p role="alert">{{error()}}</p>}
    @if(message()){<p class="success" role="status">{{message()}}</p>}
    <h3>{{ t('検査履歴') }}</h3>
    @for(r of history;track r.id){
     <article>
       <div class="actions">
        <span class="tag" [class.idle]="r.verdict==='hold'">{{r.verdict==='hold'?t('保留'):t('合格')}}</span>
        <strong>{{r.heat}}</strong><span class="muted">{{r.inspected|date:'yyyy/MM/dd HH:mm':'+0900'}} · {{r.name}} ({{r.inspector}})</span>
       </div>
       <p style="white-space:pre-wrap;overflow-wrap:anywhere">{{r.note}}</p>
     </article>
    }@empty{<p class="muted">{{ t('検査記録はありません。') }}</p>}
   }@else{<p role="status">{{ t('検査履歴を取得中…') }}</p>}
 </section>`
})
export class InspectionPanel {
 readonly t=t;
 readonly job=input.required<string>();
 readonly completed=input.required<boolean>();
 readonly closed=output<void>();
 readonly changed=output<void>();
 readonly session=inject(Session);
 private readonly http=inject(HttpClient);
 readonly records=httpResource<Inspection[]>(()=>this.path());
 readonly form=inject(FormBuilder).nonNullable.group({
    heat:['',[Validators.required,Validators.pattern(/\S/),Validators.maxLength(48)]],
    note:['',[Validators.required,Validators.pattern(/\S/),Validators.maxLength(1000)]],
    verdict:['',Validators.required]
 });
 readonly busy=signal(false);
 readonly error=signal('');
 readonly message=signal('');
 private path(){return '/api/production/'+encodeURIComponent(this.job())+'/inspections';}
 inspect(){
    if(this.busy()||this.form.invalid||!this.records.hasValue()||this.records.isLoading())return;
    const previous=this.records.value()[0]?.id??0;
    if(!confirm(t('検査結果を記録しますか？')))return;
    this.busy.set(true);this.error.set('');this.message.set('');
    const data=this.form.getRawValue();
    this.http.post(this.path(),{...data,previous}).subscribe({
      next:()=>{this.form.reset({heat:data.heat});this.busy.set(false);this.message.set(t('判定を記録しました。'));this.records.reload();this.changed.emit();},
      error:()=>{this.busy.set(false);this.error.set(t('登録できません。最新の判定と完了状態を確認してください。'));this.records.reload();this.changed.emit();}
    });
 }
}
