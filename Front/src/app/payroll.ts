import {Component,computed,inject,signal,effect} from '@angular/core';
import {HttpClient,httpResource} from '@angular/common/http';
import {CurrencyPipe} from '@angular/common';
import {ActivatedRoute,RouterLink} from '@angular/router';
import {FormControl,ReactiveFormsModule} from '@angular/forms';
import {MatButtonModule} from '@angular/material/button';
import {MatInputModule} from '@angular/material/input';
import {MatSelectModule} from '@angular/material/select';
import {Access,payText} from './pay-text';
import {ListState,ListControls} from './list-controls';
import {t} from './i18n';

interface Row {
 employee:string;name:string;department:string;team:string;days:number;hours:number;overtime:number;
 annual:number;base:number;premium:number;bonus:number;gross:number;
 needed:'manager'|'head'|'president'|'done';unfinished:boolean;submitted:boolean;
 first_by:string;final_by:string;submitted_by:string;processed_by:string;
 id:string;notice:string;stage:number;proposed:number;outcome:'agreed'|'failed'|null;
 effective:string;eligible:boolean;editable:boolean;signed:string;sent:boolean|null;
}
const previous=new Date();
previous.setDate(1);
previous.setMonth(previous.getMonth()-1);
@Component({
 imports:[RouterLink,ReactiveFormsModule,MatButtonModule,MatInputModule,MatSelectModule,CurrencyPipe,ListControls],
 templateUrl:'./payroll.html',
 styles:`
 .panel{margin-block:18px}
 .bar{display:flex;align-items:center;gap:12px;flex-wrap:wrap}
 .scroll{overflow:auto}
 dl{display:grid;grid-template-columns:repeat(auto-fit,minmax(165px,1fr));gap:18px}
 dt{font-size:13px;color:#516479}
 dd{margin:6px 0;font-weight:600}
 td,th{white-space:nowrap;font-variant-numeric:tabular-nums}
 h2{overflow-wrap:anywhere}
 `
})
export class Payroll {
 readonly target=signal(inject(ActivatedRoute).snapshot.queryParamMap.get('employee'));
 constructor(){
   const pending=effect(()=>{
     if(!this.target()||this.area!=='salary'||!this.data.hasValue())return;
     const row=this.rows().find(r=>r.editable);
     if(row){this.show(row);this.editing.set(true);}
     pending.destroy();
   });
 }
 readonly area=inject(ActivatedRoute).snapshot.data['area'] as 'review'|'lines'|'salary';
 readonly p=payText;
 readonly amounts=['base','premium','bonus','gross'] as const;
 readonly t=t;
 readonly stages=[this.p.pending,this.p.lead,this.p.negotiator,this.p.finance,this.p.president,this.p.done];
 readonly list=new ListState();
 readonly pickedMonth=signal('');
 readonly month=computed(()=>this.pickedMonth()||
   (this.area==='lines'&&this.access.hasValue()&&this.access.value()[0]?.latest)||
   previous.getFullYear()+'-'+String(previous.getMonth()+1).padStart(2,'0'));
 readonly access=httpResource<Access[]>(()=>'/api/pay/access');
 readonly data=httpResource<Row[]>(()=>this.area==='lines'&&this.access.isLoading()?undefined:'/api/pay/list/'+this.area+'?month='+this.month());
 readonly rows=computed(()=>this.data.hasValue()?this.data.value().filter(r=>!this.target()||this.area!=='salary'||r.employee===this.target()):[]);
 readonly ready=computed(()=>this.rows().filter(r=>r.eligible));
 readonly canSubmit=computed(()=>{
   const me=this.access.hasValue()?this.access.value()[0]:null;
   const own=this.rows().filter(r=>r.department===me?.department);
   return me?.head && own.length>0 && own.every(r=>r.final_by&&!r.submitted&&!r.unfinished);
 });
 readonly busy=signal(false);
 readonly message=signal('');
 readonly detail=signal<Row|null>(null);
 readonly editing=signal(false);
 readonly outcome=new FormControl('agreed',{nonNullable:true});
 readonly amount=new FormControl<number|null>(null);
 private readonly http=inject(HttpClient);
 change(value:string){
   if(!/^\d{4}-\d\d$/.test(value))return;
   this.pickedMonth.set(value);this.list.page.set(1);this.message.set('');this.detail.set(null);
 }
 show(row:Row|null){
   this.detail.set(row);this.editing.set(false);this.amount.reset();this.outcome.reset();this.message.set('');
 }
 bulk(){
   if(confirm(this.p.confirm+' ('+this.ready().length+')'))this.run(this.area==='review'?'approve':'decide',this.ready());
 }
 run(action:string,rows:Row[]){
   if(this.busy())return;
   this.busy.set(true);this.message.set('');
   this.http.post('/api/pay/'+action+'?month='+this.month(),{
     keys:rows.map(r=>this.area==='salary'?r.id:r.employee),stage:rows[0]?.stage??0,
     outcome:this.outcome.value,amount:this.amount.value
   }).subscribe({
     next:()=>{this.show(null);this.message.set(this.p.success);this.busy.set(false);this.data.reload();},
     error:()=>{this.message.set(this.p.error);this.busy.set(false);}
   });
 }
}
