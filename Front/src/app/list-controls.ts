import {MatButtonModule} from '@angular/material/button';
import {MatInputModule} from '@angular/material/input';
import {MatFormFieldModule} from '@angular/material/form-field';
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
 imports:[MatButtonModule,MatInputModule,MatFormFieldModule],
 template:`
 <div class="controls">
  @if(!bottom()){
   <mat-form-field appearance="outline" subscriptSizing="dynamic">
     <mat-label>{{t('表示件数')}}</mat-label>
     <select matNativeControl #sizePicker [value]="state().size()" (change)="state().resize(+sizePicker.value);turned.emit()">
       @for(n of [10,20,50];track n){<option [value]="n">{{n}}</option>}
       @if(session.profile.value()?.admin){<option value="0">{{t('すべて')}}</option>}
     </select>
   </mat-form-field>
  }
  <span>{{total()}} {{t('件')}}</span>
  <div class="paging">
    <button mat-stroked-button type="button" [disabled]="state().page()===1" (click)="move(-1)">{{t('前へ')}}</button>
    <span>{{state().page()}} / {{last()}}</span>
    <button mat-stroked-button type="button" [disabled]="state().page()>=last()" (click)="move(1)">{{t('次へ')}}</button>
  </div>
 </div>`,
 styles:`
 :host{display:block;margin:14px 0}
 .controls,.paging{display:flex;align-items:center;gap:10px;flex-wrap:wrap;font-size:14px;color:#455e73}
 .controls{justify-content:flex-end}
 .paging{flex-wrap:nowrap;font-variant-numeric:tabular-nums}
 mat-form-field{width:145px;--mat-form-field-container-height:44px;--mat-form-field-container-vertical-padding:10px}
 button{min-width:74px}
 @media(max-width:600px){.controls,.paging{justify-content:center}.paging{width:100%}}
 @media print{:host{display:none}}
 `
})
export class ListControls {
 readonly bottom=input(false);
 readonly turned=output<void>();
 last(){return this.state().size()?Math.max(1,Math.ceil(this.total()/this.state().size())):1;}
 move(step:number){this.state().page.update(page=>page+step);this.turned.emit();}
 readonly session=inject(Session);
 readonly t=t;
 readonly state=input.required<ListState>();
 readonly total=input.required<number>();
}

@Component({
 selector:'remove-record',imports:[MatButtonModule],
 template:`
 @if(session.profile.value()?.admin){
   <button mat-button type="button" [disabled]="busy()" (click)="remove()">{{t('削除')}}</button>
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
