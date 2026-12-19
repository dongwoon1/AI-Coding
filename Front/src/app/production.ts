import {CalendarButton} from './calendar-button';
import {ListState,ListControls,RemoveRecord} from './list-controls';
import {MatSelectModule} from '@angular/material/select';
import { t } from './i18n';
import {takeUntilDestroyed} from '@angular/core/rxjs-interop';
import {InspectionPanel} from './inspection';
import {Component,inject,signal} from '@angular/core';
import {DatePipe,DecimalPipe} from '@angular/common';
import {HttpClient,httpResource} from '@angular/common/http';
import {FormBuilder,ReactiveFormsModule,Validators} from '@angular/forms';
import {ActivatedRoute,RouterLink} from '@angular/router';
import {MatButtonModule} from '@angular/material/button';
import {MatFormFieldModule} from '@angular/material/form-field';
import {MatInputModule} from '@angular/material/input';
import {Session} from './session';
import {Movement,Source} from './movement';
import type {Choice} from './directory';
import {tokyoDate} from './dates';

interface Job {
 code:string;heat:string|null;verdict:string|null;reference:string|null;line:number|null;product:string;name:string;unit:string;
 quantity:number;due:string;completed:string|null;warehouse:string|null;total:number;
}
@Component({
 imports:[CalendarButton,ListControls,RemoveRecord,MatSelectModule,InspectionPanel,DecimalPipe,DatePipe,RouterLink,ReactiveFormsModule,MatButtonModule,MatInputModule,MatFormFieldModule,Movement],
 templateUrl:'./production.html'
})
export class Production {
 readonly t=t;
 readonly listState=new ListState();
 readonly session=inject(Session);
 private readonly fb=inject(FormBuilder).nonNullable;
 private readonly http=inject(HttpClient);
 readonly page=this.listState.page;
 readonly query=signal('');
 readonly filters=this.fb.group({q:'',status:'all'});
 readonly rows=httpResource<Job[]>(()=>'/api/production?page='+this.page()+this.listState.params()+this.query());
 readonly open=signal(false);
 readonly busy=signal(false);
 readonly items=httpResource<Choice[]>(()=>this.open()?'/api/choices/items':undefined);
 readonly error=signal('');
 readonly message=signal('');
 readonly material=signal('');
 issue(job:Job){this.message.set('');this.material.set(job.code);window.scrollTo({top:0,behavior:'smooth'});}
 issued(){this.material.set('');this.message.set(t('材料払出を記録しました。'));}
 readonly inspecting=signal<Job|null>(null);
 inspect(job:Job){this.inspecting.set(job);window.scrollTo({top:0,behavior:'smooth'});}
 readonly completion=signal<Source|null>(null);
 readonly today=tokyoDate();
 private readonly codeRule=Validators.pattern(/^[A-Za-z0-9][A-Za-z0-9_-]{0,31}$/);
 readonly form=this.fb.group({
   code:['',[Validators.required,this.codeRule]],product:['',Validators.required],
   quantity:[1,[Validators.required,Validators.min(0.001),Validators.pattern(/^\d+(\.\d{1,3})?$/)]],
   due:[this.today,Validators.required],order:['',this.codeRule],line:this.fb.control<number|null>(null,Validators.min(1))
 });
 constructor(){
    inject(ActivatedRoute).queryParamMap.pipe(takeUntilDestroyed()).subscribe(params=>{
    if(params.has('q')){this.filters.reset({q:params.get('q')??''});this.apply();}
    const status=params.get('status');
    if(status==='open'||status==='late'){this.filters.patchValue({status});this.apply();}
    if(params.has('order') && this.session.profile.value()?.admin){
       this.create();
       this.form.patchValue({order:params.get('order')!,line:Number(params.get('line')),product:params.get('item')??'',quantity:Number(params.get('quantity'))});
    }
    });
 }
 apply(){
   const {q,status}=this.filters.getRawValue();
   this.query.set('&q='+encodeURIComponent(q.trim())+'&status='+status);
   this.page.set(1);this.rows.reload();
 }
 create(){this.open.set(true);this.error.set('');this.message.set('');this.form.reset();}
 submit(){
    if(this.form.invalid||this.busy())return;
    const data=this.form.getRawValue();
    if(!!data.order!==!!data.line || (data.line!==null && !Number.isInteger(data.line))){
       this.error.set(t('受注番号と明細行番号はセットで入力してください。'));return;
    }
    this.busy.set(true);this.error.set('');
    this.http.post('/api/production',{...data,order:data.order||null}).subscribe({
       next:()=>{this.busy.set(false);this.open.set(false);this.message.set(t('製造指示を登録しました。'));this.filters.reset({q:data.code});this.apply();},
       error:e=>{this.busy.set(false);this.error.set(e.status===409?t('番号の重複、受注残数、納期、品目を確認してください。'):t('登録できませんでした。入力内容を確認してください。'));}
    });
 }
 finish(job:Job){
    this.message.set('');
    this.completion.set({job:job.code,item:job.product,quantity:job.quantity});
    window.scrollTo({top:0,behavior:'smooth'});
 }
 posted(){
    this.completion.set(null);this.message.set(t('製造完了と入庫を記録しました。'));this.apply();
 }
}
