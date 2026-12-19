import {Component,inject,input,output,signal} from '@angular/core';
import {HttpClient} from '@angular/common/http';
import {Session} from './session';
import {t} from './i18n';

export class ListState {
 readonly size=signal(10);
 readonly page=signal(1);
 resize(value:number){this.page.set(1);this.size.set(value);}
 params(){return this.size()===10?'':'&size='+this.size();}
 slice<T>(rows:T[]){
   const limit=this.size();
   return limit?rows.slice((this.page()-1)*limit,this.page()*limit):rows;
 }
}

@Component({
 selector:'list-controls',
 template:`
 <div class="controls">
  <label>{{t('表示件数')}}
   <select #picker [value]="state().size()" (change)="state().resize(+picker.value)">
     @for(n of [10,20,50];track n){<option [value]="n">{{n}}</option>}
     @if(session.profile.value()?.admin){<option value="0">{{t('すべて')}}</option>}
   </select>
  </label>
  @if(total()!==undefined){
   <span>{{total()}} {{t('件')}}</span>
   @if(state().size() && total()!>state().size()){
    <button type="button" [disabled]="state().page()===1" (click)="state().page.set(state().page()-1)">{{t('前へ')}}</button>
    {{state().page()}} {{t('ページ')}}
    <button type="button" [disabled]="state().page()*state().size()>=total()!" (click)="state().page.set(state().page()+1)">{{t('次へ')}}</button>
   }
  }
 </div>`,
 styles:`
 :host{display:block;margin:12px 0}
 .controls,label{display:flex;align-items:center;gap:10px;flex-wrap:wrap;font-size:14px;color:#455e73}
 .controls{justify-content:flex-end}
 button,select{padding:6px 10px;border:1px solid #bdcdd7;border-radius:8px;background:white;color:#0b605e}
 button:disabled{opacity:.5}
 @media print{:host{display:none}}
 `
})
export class ListControls {
 readonly session=inject(Session);
 readonly t=t;
 readonly state=input.required<ListState>();
 readonly total=input<number>();
}

@Component({
 selector:'remove-record',
 template:`
 @if(session.profile.value()?.admin){
   <button type="button" [disabled]="busy()" (click)="remove()">{{t('削除')}}</button>
   @if(failed()){<span role="alert">{{t('削除できません。関連データや状態を確認してください。')}}</span>}
 }`,
 styles:`
 button{color:#a12b35;background:transparent;border:0;border-radius:6px;padding:8px 12px;font-size:14px}
 button:hover{background:#fff0ef}span{white-space:normal;display:block;max-width:280px}
 @media print{:host{display:none}}
 `
})
export class RemoveRecord {
 readonly session=inject(Session);
 private readonly http=inject(HttpClient);
 readonly t=t;
 readonly area=input.required<string>();
 readonly recordKey=input.required<string>();
 readonly label=input<string>();
 readonly removed=output<void>();
 readonly busy=signal(false);
 readonly failed=signal(false);
 remove(){
   if(this.busy()||!confirm((this.label()||this.recordKey())+'\n'+t('一覧から削除しますか？履歴は保持されます。')))return;
   this.busy.set(true);this.failed.set(false);
   this.http.delete('/api/records/'+this.area()+'/'+encodeURIComponent(this.recordKey())).subscribe({
     next:()=>this.removed.emit(),error:()=>{this.busy.set(false);this.failed.set(true);}
   });
 }
}
