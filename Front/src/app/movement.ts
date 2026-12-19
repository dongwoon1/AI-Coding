import { t } from './i18n';
import {Component, inject, Input, OnInit, output, signal} from '@angular/core';
import {HttpClient,httpResource} from '@angular/common/http';
import {FormBuilder,ReactiveFormsModule,Validators} from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import type {Choice} from './directory';

export interface Source {
  item:string; quantity:number; order?:string; line?:number; job?:string; outbound?:boolean;
}

@Component({
 selector:'portal-movement',
 imports:[ReactiveFormsModule,MatButtonModule,MatFormFieldModule,MatInputModule],
 template:`
 <form class="panel" [formGroup]="form" (ngSubmit)="submit()">
  <h2>{{materialFor?t('材料払出'):source?.job?t('製造完了・入庫'):source?.order?(source?.outbound?t('出荷'):t('入荷')):t('在庫調整')}}
    {{materialFor||source?.job||source?.order}} @if(source?.line){ {{ t('/ 明細') }} {{source?.line}} }</h2>
  @if(source){<p>{{ t('品目') }} {{source.item}} · {{source.job?t('製造数量'):t('残数量')}} {{source.quantity}}</p>}
  <div class="fields">
   <mat-form-field appearance="outline"><mat-label>{{ t('倉庫') }}</mat-label><select matNativeControl formControlName="warehouse">
    <option value="">{{ t('選択してください') }}</option>
    @for(w of warehouses.hasValue()?warehouses.value():[];track w.code){<option [value]="w.code">{{w.name}} ({{w.code}})</option>}
   </select></mat-form-field>
   @if(!source){
    <mat-form-field appearance="outline"><mat-label>{{ t('品目') }}</mat-label><select matNativeControl formControlName="item">
     <option value="">{{ t('選択してください') }}</option>
     @for(item of items.hasValue()?items.value():[];track item.code){<option [value]="item.code">{{item.name}} ({{item.code}})</option>}
    </select></mat-form-field>
    @if(!materialFor){
    <mat-form-field appearance="outline"><mat-label>{{ t('区分') }}</mat-label><select matNativeControl formControlName="direction"><option value="in">{{ t('入庫') }}</option><option value="out">{{ t('出庫') }}</option><option value="transfer">{{ t('倉庫間移動') }}</option></select></mat-form-field>
    @if(form.controls.direction.value==='transfer'){
     <mat-form-field appearance="outline"><mat-label>{{ t('移動先倉庫') }}</mat-label><select matNativeControl formControlName="destination">
      <option value="">{{ t('移動先を選択') }}</option>
      @for(w of warehouses.hasValue()?warehouses.value():[];track w.code){<option [disabled]="form.controls.warehouse.value===w.code" [value]="w.code">{{w.name}} ({{w.code}})</option>}
     </select></mat-form-field>
    }
    }
   }
   <mat-form-field appearance="outline"><mat-label>{{ t('数量') }}</mat-label><input matInput formControlName="quantity" type="number" step="0.001" min="0.001" [readonly]="!!source?.job"><mat-error>{{ t('数量・残数量を確認してください。') }}</mat-error></mat-form-field>
   <mat-form-field appearance="outline"><mat-label>{{ t('理由') }}</mat-label><input matInput formControlName="reason" maxlength="160"></mat-form-field>
  </div>
  @if(warehouses.error()||items.error()){<p role="alert">{{ t('候補の取得に失敗しました。') }}<button mat-button type="button" (click)="warehouses.reload();items.reload()">{{ t('再試行') }}</button></p>}
  @if(error()){<p role="alert">{{error()}}</p>}
  <div class="actions"><button mat-flat-button [disabled]="busy()">{{ t('在庫に反映') }}</button>
   <button mat-button type="button" [disabled]="busy()" (click)="closed.emit()">{{ t('キャンセル') }}</button></div>
 </form>`
})
export class Movement implements OnInit {
 readonly t=t;
 @Input() source?: Source;
 @Input() materialFor?:string;
 readonly closed=output<void>();
 readonly posted=output<number>();
 private readonly http=inject(HttpClient);
 readonly busy=signal(false);
 readonly error=signal('');
 readonly warehouses=httpResource<Choice[]>(()=>'/api/choices/warehouses');
 readonly items=httpResource<Choice[]>(()=>'/api/choices/items');
 readonly form=inject(FormBuilder).nonNullable.group({
    item:['',Validators.required],warehouse:['',Validators.required],direction:'in',destination:'',
    quantity:[1,[Validators.required,Validators.min(0.001),Validators.pattern(/^\d+(\.\d{1,3})?$/)]],
    reason:['',[Validators.required,Validators.pattern(/\S/)]]
 });
 private readonly id=crypto.randomUUID();
 ngOnInit(){
    const src=this.source;
    if(this.materialFor)this.form.patchValue({direction:'out',reason:t('材料払出')});
    if(src){
      this.form.controls.quantity.addValidators(Validators.max(src.quantity));
      this.form.patchValue({item:src.item,quantity:src.quantity,direction:src.outbound?'out':'in',
        reason:src.job?t('製造完了'):src.outbound?t('出荷'):t('入荷')});
    }
 }
 submit(){
    if(this.busy()||this.form.invalid)return;
    const {quantity,direction,item,warehouse,reason,destination}=this.form.getRawValue();
    if(direction==='transfer'&&(!destination||destination===warehouse)){
       this.error.set(t('移動元と異なる倉庫を選択してください。'));return;
    }
    if(!confirm(warehouse+' / '+item+' ' + t('を') + ' '+quantity+' '+(direction==='in'?t('入庫'):direction==='transfer'?destination+' ' + t('へ移動'):t('出庫'))+t('しますか？')))return;
    this.busy.set(true);this.error.set('');
    const body={id:this.id,item,warehouse,reason,delta:direction==='in'?quantity:-quantity,
      destination:direction==='transfer'?destination:undefined,materialFor:this.materialFor,job:this.source?.job,order:this.source?.order,line:this.source?.line};
    this.http.post<{balance:number}>('/api/movements',body).subscribe({
       next:r=>{this.busy.set(false);this.posted.emit(r.balance);},
       error:e=>{this.busy.set(false);this.error.set(e.status===409?t('在庫不足、残数量超過または登録済みです。履歴をご確認ください。'):t('登録結果を確認できません。再操作の前に履歴をご確認ください。'));}
    });
 }
}
