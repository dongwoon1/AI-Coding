import {CalendarButton} from './calendar-button';
import {ListState,ListControls,RemoveRecord} from './list-controls';
import {MatSelectModule} from '@angular/material/select';
import {language} from './i18n';
import { t } from './i18n';
import {takeUntilDestroyed} from '@angular/core/rxjs-interop';
import { Component, inject, signal } from '@angular/core';
import { DatePipe,DecimalPipe,CurrencyPipe } from '@angular/common';
import { HttpClient, httpResource } from '@angular/common/http';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { Session } from './session';
import type { Choice } from './directory';

interface Order { done:boolean;cancelled:string|null;editor:string|null;reason:string|null; code:string;date:string;partner:string;owner:string;amount:number;lines:number;total:number }
interface Detail { line:number;item:string;name:string;quantity:number;price:number;amount:number;unit:string; remaining:number; unplanned:number }
import {tokyoDate} from './dates';
import {Movement,Source} from './movement';

@Component({
 imports:[CalendarButton,CurrencyPipe,ListControls,RemoveRecord,MatSelectModule,DatePipe,Movement,ReactiveFormsModule,DecimalPipe,RouterLink,MatButtonModule,MatInputModule,MatFormFieldModule],
 templateUrl:'./orders.html',
 styles:[`
  @media print { .actions,.pager,.toolbar,button,.back,.success,.no-print,tr.exclude{display:none!important} .scroll{overflow:visible;border:none} table{white-space:normal;font-size:10pt} th,td{padding:8px} }
   .row{display:grid;grid-template-columns:2fr 1fr 1fr auto;align-items:start;gap:10px}
   .row mat-form-field{min-width:0;width:100%}
   .detail{white-space:normal;background:#f5fafb;padding:20px}
   .row button{margin-top:8px}
   @media(max-width:780px){.row{grid-template-columns:1fr 1fr;margin-bottom:16px;border-bottom:1px solid #dde5ec}.row mat-form-field:first-child{grid-column:1/-1}}
 `]
})
export class OrdersPage {
 readonly t=t;
 readonly listState=new ListState();
 readonly language=language;
 readonly movement=signal<Source|null>(null);
 move(order:string,line:Detail){
   this.movement.set({order,line:line.line,item:line.item,quantity:line.remaining,outbound:!this.purchase});
   this.message.set('');window.scrollTo({top:0,behavior:'smooth'});
 }
 posted(){this.movement.set(null);this.message.set(t('入出庫を反映しました。'));this.details.reload();this.orders.reload();}
 readonly session=inject(Session);
 readonly purchase=inject(ActivatedRoute).snapshot.routeConfig?.path==='purchases';
 readonly label=this.purchase?t('発注'):t('受注');
 readonly kind=this.purchase?'purchase':'sale';
 private readonly fb=inject(FormBuilder).nonNullable;
 private readonly http=inject(HttpClient);
 readonly filters=this.fb.group({q:'',partner:'',status:'all',from:'',to:''});
 readonly query=signal('');
 readonly page=this.listState.page;
 readonly cancellation=signal('');
 readonly cancelReason=this.fb.control('',[Validators.required,Validators.pattern(/\S/),Validators.maxLength(240)]);
 readonly cancelError=signal('');
 readonly selected=signal('');
 readonly open=signal(false);
 readonly busy=signal(false);
 readonly message=signal('');
 readonly error=signal('');
 readonly orders=httpResource<Order[]>(()=>'/api/orders?kind='+this.kind+'&page='+this.page()+this.listState.params()+this.query());
 readonly details=httpResource<Detail[]>(()=>this.selected()?'/api/orders/'+encodeURIComponent(this.selected()):undefined);
 readonly partners=httpResource<Choice[]>(()=>this.open()?'/api/choices/partners':undefined);
 readonly items=httpResource<Choice[]>(()=>this.open()?'/api/choices/items':undefined);
 readonly form=this.fb.group({
   code:['',[Validators.required,Validators.pattern(/^[A-Za-z0-9][A-Za-z0-9_-]{0,31}$/)]],
   partner:['',Validators.required],date:[tokyoDate(),Validators.required],
   lines:this.fb.array([this.line()])
 });
 constructor(){
   inject(ActivatedRoute).queryParamMap.pipe(takeUntilDestroyed()).subscribe(params=>{
     if(params.has('partner')||params.has('status')||params.has('q')){
       this.filters.reset({q:params.get('q')??'',status:params.get('status')==='open'?'open':'all',partner:params.get('partner')??''});
       this.apply();
     }
   });
 }
 private line(){
   return this.fb.group({
     item:['',Validators.required],
     quantity:[1,[Validators.required,Validators.min(0.001),Validators.max(999999999999.999),Validators.pattern(/^\d+(\.\d{1,3})?$/)]],
     unitPrice:[0,[Validators.required,Validators.min(0),Validators.max(9999999999999.99),Validators.pattern(/^\d+(\.\d{1,2})?$/)]]
   });
 }
 print(){window.print();}
 beginCancel(code:string){this.cancelError.set('');this.cancelReason.reset();this.cancellation.set(code);}
 cancelOrder(code:string){
    if(this.cancelReason.invalid||this.busy()||this.cancellation()!==code)return;
    if(!confirm(this.label+t('番号') + ' '+code+' ' + t('を取り消しますか？この操作は元に戻せません。')))return;
    this.busy.set(true);this.cancelError.set('');
    this.http.post('/api/orders/'+encodeURIComponent(code)+'/cancel',{reason:this.cancelReason.value}).subscribe({
       next:()=>{this.busy.set(false);this.cancellation.set('');this.message.set(code+' ' + t('を取り消しました。'));this.orders.reload();},
       error:()=>{this.busy.set(false);this.cancelError.set(t('取り消せません。製造指示・入出庫・取消済みの有無をご確認ください。'));}
    });
 }
 addLine(){if(this.form.controls.lines.length<100)this.form.controls.lines.push(this.line());}
 removeLine(index:number){if(this.form.controls.lines.length>1)this.form.controls.lines.removeAt(index);}
 apply(){
   const {q,from,to,status,partner}=this.filters.getRawValue();
   if(this.filters.invalid || (from && to && from>to))return;
   this.page.set(1);this.selected.set('');this.cancellation.set('');
   this.query.set('&partner='+encodeURIComponent(partner)+'&status='+status+'&q='+encodeURIComponent(q.trim())+(from?'&from='+from:'')+(to?'&to='+to:''));
   this.orders.reload();
 }
 create(){
   this.open.set(true);this.message.set('');this.error.set('');
   this.form.controls.lines.clear();this.addLine();this.form.reset({date:tokyoDate()});
 }
 save(){
   if(this.busy()||this.form.invalid)return;
   this.busy.set(true);this.error.set('');
   const body={...this.form.getRawValue(),kind:this.kind};
   this.http.post('/api/orders',body).subscribe({
     next:()=>{this.busy.set(false);this.open.set(false);this.message.set(body.code+' ' + t('を登録しました。'));this.filters.reset({q:body.code});this.apply();this.selected.set(body.code);},
     error:e=>{this.busy.set(false);this.error.set(e.status===409?t('同じ番号がすでに登録されています。'):t('登録できません。入力内容を確認してください。'));}
   });
 }
}
