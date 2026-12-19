import {payText} from './pay-text';
import {ListState,ListControls,RemoveRecord} from './list-controls';
import {AuthorContact} from './author-contact';
import { t, menuLabel, locale } from './i18n';
import { Component,computed,inject,signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { HttpClient,httpResource } from '@angular/common/http';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormBuilder,FormControl,ReactiveFormsModule,Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { RouterLink } from '@angular/router';
import { Session } from './session';
import { Punch } from './punch';

interface PortalModule {id:number;category:string;name:string;description:string}
interface Summary {sales:number;purchases:number;jobs:number;late:number}
interface Notice {more:boolean;code:string;title:string;author:string;department:string|null;position:string|null;external:boolean;email:string|null;body:string;published:string|null;total:number}

@Component({
 selector:'portal-home',
 imports:[ListControls,RemoveRecord,AuthorContact,DatePipe,Punch,RouterLink,ReactiveFormsModule,MatButtonModule,MatFormFieldModule,MatInputModule],
 templateUrl:'./home.html',styleUrl:'./home.css'
})
export class Home {
 readonly pay=payText;
 readonly t=t;
 readonly listState=new ListState();
 readonly session=inject(Session);
 private readonly http=inject(HttpClient);
 readonly modules=httpResource<PortalModule[]>(()=>'/api/modules');
 readonly summary=httpResource<Summary[]>(()=>'/api/dashboard');
 readonly page=this.listState.page;
 readonly notices=httpResource<Notice[]>(()=>'/api/announcements?page='+this.page()+this.listState.params());
 readonly search=new FormControl('',{nonNullable:true});
 private readonly query=toSignal(this.search.valueChanges,{initialValue:''});
 readonly today=new Intl.DateTimeFormat(locale,{dateStyle:'full',timeZone:'Asia/Tokyo'}).format(new Date());
 readonly routes:Record<number,string>={1:'/orders',2:'/partners',3:'/production',4:'/purchases',5:'/inventory',6:'/employees',7:'/attendance',8:'/accounts'};
 readonly icons:Record<number,string>={
   1:'M5 3h14v18H5zM9 8h6M9 12h6M9 16h4',
   2:'M2 21h20M4 21V4h10v17M14 10h6v11M8 8h2M8 12h2M8 16h2',
   3:'M2 21V10l7-4v5l6-4v5h7v9zM18 12V3h3v9M6 16h2M12 16h2M18 16h1',
   4:'M2 17V5h13v12H9M15 9h4l3 4v4h-2M6 15a3 3 0 1 0 0 6 3 3 0 1 0 0-6M18 15a3 3 0 1 0 0 6 3 3 0 1 0 0-6',
   5:'M2 7l10-5 10 5v10l-10 5-10-5zM2 7l10 5 10-5M12 12v10M7 5l10 5',
   6:'M9 4a4 4 0 1 0 0 8 4 4 0 1 0 0-8M2 20a7 6 0 0 1 14 0M16 5a4 4 0 0 1 0 7M17 15q5 1 5 5',
   7:'M12 2a10 10 0 1 0 0 20 10 10 0 1 0 0-20M12 6v6l4 2',
   8:'M5 10h14v11H5zM8 10V7a4 4 0 0 1 8 0v3M12 14v3'
 };
 readonly results=computed(()=>{
   const term=this.query().trim();
   return this.modules.hasValue()?this.modules.value().map(item=>({...item,
      category:menuLabel(item.category), name:menuLabel(item.name),description:menuLabel(item.description)
    })).filter(item=>
     !!this.routes[item.id] && (item.id!==6||this.session.profile.value()?.admin) &&
     [item.name,item.category,item.description].some(value=>value.includes(term))):[];
 });
 readonly writing=signal(false);
 readonly busy=signal(false);
 readonly error=signal('');
 readonly confirmation=signal('');
 readonly form=inject(FormBuilder).nonNullable.group({
    title:['',[Validators.required,Validators.maxLength(100),Validators.pattern(/\S/)]],
    body:['',[Validators.required,Validators.maxLength(10000),Validators.pattern(/\S/)]]
 });
 files:File[]=[];
 readonly extensions='.txt,.pdf,.png,.jpg,.jpeg,.webp,.mp4,.webm';
 selectFiles(input:HTMLInputElement){
    this.files=Array.from(input.files??[]);
    const invalid=this.files.length>5 || this.files.reduce((sum,file)=>sum+file.size,0)>20*1024*1024 ||
      this.files.some(file=>!file.size || !this.extensions.split(',').some(ext=>file.name.toLowerCase().endsWith(ext)));

    this.error.set(invalid?t('添付ファイル')+' · '+t('最大5件・合計20MB')+' · '+this.extensions:'');
    if(invalid){input.value='';this.files=[];}
 }
 publish(){
   if(this.busy()||this.form.invalid)return;
   if(!confirm(t('全社員にお知らせを掲載しますか？')))return;
   this.busy.set(true);this.error.set('');
   const data=new FormData();
   data.set('title',this.form.controls.title.value);
   data.set('body',this.form.controls.body.value);
   for(const file of this.files)data.append('files',file);
   this.http.post('/api/announcements',data).subscribe({
     next:()=>{this.busy.set(false);this.writing.set(false);this.form.reset();this.files=[];this.page.set(1);this.notices.reload();this.confirmation.set(t('お知らせを掲載しました。'));},
     error:()=>{this.busy.set(false);this.error.set(t('掲載できませんでした。内容を確認してください。'));}
   });
 }
}
