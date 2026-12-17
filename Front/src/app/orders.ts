import { Component, inject, signal } from '@angular/core';
import { DecimalPipe } from '@angular/common';
import { HttpClient, httpResource } from '@angular/common/http';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { Session } from './session';
import type { Choice } from './directory';

interface Order { done:boolean; code:string;date:string;partner:string;owner:string;amount:number;lines:number;total:number }
interface Detail { line:number;item:string;name:string;quantity:number;price:number;amount:number;unit:string; remaining:number; unplanned:number }
import {tokyoDate} from './dates';
import {Movement,Source} from './movement';

@Component({
 imports:[Movement,ReactiveFormsModule,DecimalPipe,RouterLink,MatButtonModule,MatInputModule,MatFormFieldModule],
 templateUrl:'./orders.html',
 styles:[`
   .row{display:grid;grid-template-columns:2fr 1fr 1fr auto;align-items:start;gap:10px}
   .row mat-form-field{min-width:0;width:100%}
   .detail{white-space:normal;background:#f5fafb;padding:20px}
   .row button{margin-top:8px}
   @media(max-width:780px){.row{grid-template-columns:1fr 1fr;margin-bottom:16px;border-bottom:1px solid #dde5ec}.row mat-form-field:first-child{grid-column:1/-1}}
 `]
})
export class OrdersPage {
 readonly movement=signal<Source|null>(null);
 move(order:string,line:Detail){
   this.movement.set({order,line:line.line,item:line.item,quantity:line.remaining,outbound:!this.purchase});
   this.message.set('');window.scrollTo({top:0,behavior:'smooth'});
 }
 posted(){this.movement.set(null);this.message.set('入出庫を反映しました。');this.details.reload();this.orders.reload();}
 readonly session=inject(Session);
 readonly purchase=inject(ActivatedRoute).snapshot.routeConfig?.path==='purchases';
 readonly label=this.purchase?'発注':'受注';
 readonly kind=this.purchase?'purchase':'sale';
 private readonly fb=inject(FormBuilder).nonNullable;
 private readonly http=inject(HttpClient);
 readonly filters=this.fb.group({q:'',partner:'',status:'all',from:'',to:''});
 readonly query=signal('');
 readonly page=signal(1);
 readonly selected=signal('');
 readonly open=signal(false);
 readonly busy=signal(false);
 readonly message=signal('');
 readonly error=signal('');
 readonly orders=httpResource<Order[]>(()=>'/api/orders?kind='+this.kind+'&page='+this.page()+this.query());
 readonly details=httpResource<Detail[]>(()=>this.selected()?'/api/orders/'+encodeURIComponent(this.selected()):undefined);
 readonly partners=httpResource<Choice[]>(()=>this.open()?'/api/choices/partners':undefined);
 readonly items=httpResource<Choice[]>(()=>this.open()?'/api/choices/items':undefined);
 readonly form=this.fb.group({
   code:['',[Validators.required,Validators.pattern(/^[A-Za-z0-9][A-Za-z0-9_-]{0,31}$/)]],
   partner:['',Validators.required],date:[tokyoDate(),Validators.required],
   lines:this.fb.array([this.line()])
 });
 constructor(){
   const params=inject(ActivatedRoute).snapshot.queryParamMap;
   if(params.has('partner')||params.has('status')){
     this.filters.patchValue({status:params.get('status')==='open'?'open':'all',partner:params.get('partner')??''});this.apply();
   }
 }
 private line(){
   return this.fb.group({
     item:['',Validators.required],
     quantity:[1,[Validators.required,Validators.min(0.001),Validators.max(999999999999.999),Validators.pattern(/^\d+(\.\d{1,3})?$/)]],
     unitPrice:[0,[Validators.required,Validators.min(0),Validators.max(9999999999999.99),Validators.pattern(/^\d+(\.\d{1,2})?$/)]]
   });
 }
 addLine(){if(this.form.controls.lines.length<100)this.form.controls.lines.push(this.line());}
 removeLine(index:number){if(this.form.controls.lines.length>1)this.form.controls.lines.removeAt(index);}
 apply(){
   const {q,from,to,status,partner}=this.filters.getRawValue();
   if(from && to && from>to)return;
   this.page.set(1);this.selected.set('');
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
     next:()=>{this.busy.set(false);this.open.set(false);this.message.set(body.code+' を登録しました。');this.filters.reset({q:body.code});this.apply();this.selected.set(body.code);},
     error:e=>{this.busy.set(false);this.error.set(e.status===409?'同じ番号がすでに登録されています。':'登録できません。入力内容を確認してください。');}
   });
 }
}
