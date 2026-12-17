import { Component, inject, signal } from '@angular/core';
import { HttpClient, httpResource } from '@angular/common/http';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { FormBuilder, FormControl, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { toSignal } from '@angular/core/rxjs-interop';
import { debounceTime, distinctUntilChanged, map, tap } from 'rxjs';
import { Session } from './session';

export interface Choice {code:string; name:string}
interface Entry extends Choice { extra:string|null;label:string|null;version:string;total:number }

@Component({
 imports:[ReactiveFormsModule,RouterLink,MatButtonModule,MatInputModule,MatFormFieldModule],
 templateUrl:'./directory.html'
})
export class Directory {
 readonly session=inject(Session);
 private readonly http=inject(HttpClient);
 private readonly fb=inject(FormBuilder).nonNullable;
 readonly kind=inject(ActivatedRoute).snapshot.routeConfig!.path!;
 readonly title:Record<string,string>={partners:'取引先管理',employees:'社員管理',departments:'部署管理',items:'品目管理',warehouses:'倉庫管理'};
 readonly extra=this.kind==='employees'?'部署':this.kind==='items'?'単位':'';
 readonly page=signal(1);
 readonly search=new FormControl('',{nonNullable:true});
 readonly term=toSignal(this.search.valueChanges.pipe(debounceTime(240),map(s=>s.trim()),distinctUntilChanged(),tap(()=>this.page.set(1))),{initialValue:''});
 readonly entries=httpResource<Entry[]>(()=>'/api/directory/'+this.kind+'?q='+encodeURIComponent(this.term())+'&page='+this.page());
 readonly departments=httpResource<Choice[]>(()=>this.kind==='employees'?'/api/choices/departments':undefined);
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
   this.form.reset({code:entry?.code??'', name:entry?.name??'',extra:entry?.extra??''});
   this.error.set('');this.message.set('');this.editing.set(entry);this.open.set(true);
   document.getElementById('record-form')?.scrollIntoView?.({block:'center'});
 }
 save(){
   if(this.form.invalid||this.busy())return;
   this.busy.set(true);
   this.error.set('');
   const body={...this.form.getRawValue(),version:this.editing()?.version};
   this.http.post('/api/directory/'+this.kind,body).subscribe({
     next:()=>{
       this.busy.set(false);this.open.set(false);
       this.message.set(body.code+' を保存しました。');
       this.entries.reload();
     },
     error:e=>{
       this.busy.set(false);
       this.error.set(e.status===409?'コードや名称が重複しているか、他のユーザーが更新しました。最新の一覧を確認してください。':'登録できませんでした。入力内容をご確認ください。');
     }
   });
 }
}
