import { t } from './i18n';
import { Component,ElementRef,viewChild,output,inject,AfterViewInit,computed } from '@angular/core';
import { RouterLink } from '@angular/router';
import { httpResource } from '@angular/common/http';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormControl,ReactiveFormsModule } from '@angular/forms';
import { debounceTime,distinctUntilChanged,map } from 'rxjs';
import { Session } from './session';

interface Match {area:string;code:string;name:string}
interface Link {path:string;title:string;admin?:boolean}
export const sections:Link[]=[
 {path:'',title:t('ホーム')},{path:'orders',title:t('受注管理')},{path:'purchases',title:t('調達・発注')},
 {path:'partners',title:t('取引先')},{path:'production',title:t('製造・検査')},{path:'inventory',title:t('在庫管理')},
 {path:'movements',title:t('入出庫履歴')},{path:'items',title:t('品目管理')},{path:'warehouses',title:t('倉庫管理')},
 {path:'attendance',title:t('勤怠管理')},{path:'leave',title:t('休暇申請')},
 {path:'employees',title:t('社員管理'),admin:true},{path:'departments',title:t('部署管理'),admin:true},
 {path:'reports',title:t('月次レポート'),admin:true},{path:'accounts',title:t('アカウント管理')}
];

@Component({
 selector:'portal-navigator',imports:[ReactiveFormsModule,RouterLink],
 template:`
 <dialog #dialog aria-label="{{ t('業務メニューと横断検索') }}" (close)="closed.emit()">
  <div class="search">
    <input autofocus aria-label="{{ t('業務メニューとデータを検索') }}" type="search" [formControl]="query" maxlength="80" placeholder="{{ t('業務名・取引先・品目・番号を検索') }}">
    <button type="button" (click)="dialog.close()">{{ t('閉じる') }}</button>
  </div>
  <div class="content">
   @if(links().length){
    <h2>{{ t('業務メニュー') }}</h2>
    <nav>@for(link of links();track link.path){<a [routerLink]="'/'+link.path" (click)="dialog.close()">{{link.title}}</a>}</nav>
   }
   @if(term()){
    <h2>{{ t('検索結果') }}</h2>
    @if(results.error()){<p role="alert">{{ t('検索できません。入力内容と通信状態をご確認ください。') }}</p>}
    @else if(results.hasValue()){
     @for(r of results.value();track r.area+':'+r.code){
       <a class="match" [routerLink]="'/'+r.area" [queryParams]="{q:r.code}" (click)="dialog.close()">
        <span>{{names[r.area]}}</span><strong>{{r.code}}</strong>{{r.name}}
       </a>
     }@empty{<p class="muted" role="status">{{ t('該当するデータはありません。') }}</p>}
    }@else{<p role="status">{{ t('検索中…') }}</p>}
   }
   <p class="muted">{{ t('取引先・品目・受発注・製造指示・溶鋼番号') }}@if(session.profile.value()?.admin){ {{ t('・社員') }} }{{ t('を検索します。各分類の上位候補を表示します。') }}</p>
  </div>
 </dialog>`,
 styles:[`
 dialog{width:min(700px,94vw);max-height:85vh;border:none;border-radius:18px;padding:0;color:#142e49;box-shadow:0 18px 65px #00133140}
 dialog::backdrop{background:#091f39aa}
 .search{display:flex;gap:12px;align-items:center;padding:18px;border-bottom:1px solid #dae2ec;position:sticky;top:0;background:white}
 input{min-width:0;flex:1;padding:12px;border-radius:9px;border:1px solid #8fa9bf}
 button{border:none;background:none;color:#12665f;font-weight:bold}
 .content{padding:4px 20px 15px}
 h2{font-size:15px;margin:18px 0 12px}
 nav{display:grid;grid-template-columns:repeat(auto-fit,minmax(140px,1fr));gap:8px}
 a{font-size:14px;text-decoration:none;color:#19425e;padding:12px;overflow-wrap:anywhere}
 nav a{background:#f2f6fa;border-radius:8px}
 a:hover,a:focus-visible{background:#dcf3ed;color:#115a53}
 .match{display:flex;flex-wrap:wrap;align-items:center;border-bottom:1px solid #dee7ef;gap:12px}
 .match span{font-size:12px;color:#066860;min-width:80px}
 .muted{font-size:12px;line-height:1.8}
 `]
})
export class Navigator implements AfterViewInit {
 readonly t=t;
 readonly closed=output<void>();
 readonly dialog=viewChild.required<ElementRef<HTMLDialogElement>>('dialog');
 readonly session=inject(Session);
 readonly names=Object.fromEntries(sections.map(s=>[s.path,s.title]));
 readonly query=new FormControl('',{nonNullable:true});
 readonly term=toSignal(this.query.valueChanges.pipe(map(v=>v.trim()),debounceTime(250),distinctUntilChanged()),{initialValue:''});
 readonly links=computed(()=>sections.filter(s=>(!s.admin||this.session.profile.value()?.admin)&&s.title.includes(this.term())));
 readonly results=httpResource<Match[]>(()=>this.term()?'/api/search?q='+encodeURIComponent(this.term()):undefined);
 ngAfterViewInit(){this.dialog().nativeElement.showModal();}
}
