import {Access,payText} from './pay-text';
import {MatSelectModule} from '@angular/material/select';
import {ListState,ListControls,RemoveRecord} from './list-controls';
import { t } from './i18n';
import {takeUntilDestroyed} from '@angular/core/rxjs-interop';
import { DatePipe } from '@angular/common';
import { Component, inject, signal } from '@angular/core';
import { HttpClient, httpResource } from '@angular/common/http';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { FormRecord,FormBuilder, FormControl, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { toSignal } from '@angular/core/rxjs-interop';
import { debounceTime, distinctUntilChanged, map, tap } from 'rxjs';
import { Session } from './session';

export interface Choice {code:string; name:string}
interface Snapshot {revision:number;name:string;extra:string|null;editor:string;recorded:string;profile:Record<string,string>}
interface Entry extends Choice { profile?:Record<string,string>|null; extra:string|null;label:string|null;version:string;total:number }

@Component({
 imports:[MatSelectModule,ListControls,RemoveRecord,DatePipe,ReactiveFormsModule,RouterLink,MatButtonModule,MatInputModule,MatFormFieldModule],
 templateUrl:'./directory.html'
})
export class Directory {
 readonly t=t;
 readonly listState=new ListState();
 readonly session=inject(Session);
 private readonly http=inject(HttpClient);
 private readonly fb=inject(FormBuilder).nonNullable;
 readonly kind=inject(ActivatedRoute).snapshot.routeConfig!.path!;
 readonly title:Record<string,string>={partners:t('取引先管理'),employees:t('社員管理'),departments:t('部署管理'),items:t('品目管理'),warehouses:t('倉庫管理')};
 readonly extra=this.kind==='employees'?t('部署'):this.kind==='items'?t('単位'):'';
 readonly page=this.listState.page;
 readonly search=new FormControl('',{nonNullable:true});
 readonly term=toSignal(this.search.valueChanges.pipe(debounceTime(240),map(s=>s.trim()),distinctUntilChanged(),tap(()=>this.page.set(1))),{initialValue:''});
 readonly sort=signal('code');
 readonly descending=signal(false);
 readonly columns=[['code',t('コード')],['name',t('氏名')],['department',t('部署')],['position',t('役職')]];
 orderBy(field:string){
   this.descending.set(this.sort()===field && !this.descending());
   this.sort.set(field);this.page.set(1);this.expanded.set('');
 }
 readonly entries=httpResource<Entry[]>(()=>'/api/directory/'+this.kind+'?q='+encodeURIComponent(this.term())+'&page='+this.page()+this.listState.params()+(this.kind==='employees'?'&sort='+this.sort()+'&desc='+this.descending():''));
 readonly pay=payText;
 readonly rights=httpResource<Access[]>(()=>this.kind==='employees'?'/api/pay/access':undefined);
 readonly positions=httpResource<string[]>(()=>this.kind==='employees'&&this.session.profile.value()?.admin?'/api/employee-positions':undefined);
 readonly departments=httpResource<Choice[]>(()=>this.kind==='employees'&&this.session.profile.value()?.admin?'/api/choices/departments':undefined);
 readonly labels:Record<string,string>={contact:t('担当者'),phone:t('電話番号'),email:t('メールアドレス'),address:t('住所'),type:t('取引区分'),position:t('役職'),location:t('所在地'),grade:t('鋼種・材質'),specification:t('規格・寸法'),threshold:t('補充基準数量')};
 readonly keys=({
    partners:['type','contact','phone','email','address'],employees:['position','phone','email'],
    warehouses:['location','contact','phone'],departments:['location'],items:['grade','specification','threshold']
 } as Record<string,string[]>)[this.kind];
 readonly expanded=signal('');
 readonly revisions=httpResource<Snapshot[]>(()=>this.expanded() && this.session.profile.value()?.admin?
   '/api/directory/'+this.kind+'/'+encodeURIComponent(this.expanded())+'/history':undefined);
 readonly profile=new FormRecord<FormControl<string>>({});
 constructor(){
   inject(ActivatedRoute).queryParamMap.pipe(takeUntilDestroyed()).subscribe(params=>{
     if(params.has('q'))this.search.setValue(params.get('q')??'');
   });
   for(const key of this.keys){
     const validators=[Validators.maxLength(160)];
     if(key==='position')validators.push(Validators.required);
     if(key==='email')validators.push(Validators.email);
     if(key==='phone')validators.push(Validators.pattern(/^[0-9+() -]{5,24}$/));
     if(key==='threshold')validators.push(Validators.pattern(/^\d{1,12}(\.\d{1,3})?$/));
     this.profile.addControl(key,this.fb.control('',validators));
   }
 }
 display(key:string,value?:string){
   if(!value)return '—';
   return key==='type'?({customer:t('販売先'),supplier:t('仕入先'),both:t('販売先・仕入先')} as Record<string,string>)[value]:value;
 }
 readonly form=this.fb.group({
  code:['',[Validators.required,Validators.pattern(/^[A-Za-z0-9][A-Za-z0-9_-]{0,31}$/)]],
  name:['',[Validators.required,Validators.pattern(/\S/),Validators.maxLength(100)]],
  extra:['',this.extra?[Validators.required,Validators.pattern(/\S/),Validators.maxLength(32)]:[]]
 });
 readonly editing=signal<Entry|null>(null);
 readonly open=signal(false);
 readonly busy=signal(false);
 readonly error=signal('');
 readonly message=signal('');
 show(entry:Entry|null){
   this.expanded.set('');
   this.profile.reset(entry?.profile??{});
   if(entry)this.form.controls.code.disable();else this.form.controls.code.enable();
   this.form.reset({code:entry?.code??'', name:entry?.name??'',extra:entry?.extra??''});
   this.error.set('');this.message.set('');this.editing.set(entry);this.open.set(true);
   document.getElementById('record-form')?.scrollIntoView?.({block:'center'});
 }
 save(){
   this.profile.markAllAsTouched();
   if(this.form.invalid||this.profile.invalid||this.busy())return;
   this.busy.set(true);
   this.error.set('');
   const body={...this.form.getRawValue(),code:this.editing()?.code??this.form.controls.code.value,profile:this.profile.getRawValue(),version:this.editing()?.version};
   this.http.post('/api/directory/'+this.kind,body).subscribe({
     next:()=>{
       this.busy.set(false);this.open.set(false);
       this.message.set(body.code+' ' + t('を保存しました。'));
       this.entries.reload();
     },
     error:e=>{
       this.busy.set(false);
       this.error.set(e.status===409?t('コードや名称が重複しているか、他のユーザーが更新しました。最新の一覧を確認してください。'):t('登録できませんでした。入力内容をご確認ください。'));
     }
   });
 }
}
