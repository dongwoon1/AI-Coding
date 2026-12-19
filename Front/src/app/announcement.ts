import {MatButtonModule} from '@angular/material/button';
import {AuthorContact} from './author-contact';
import {Component,inject} from '@angular/core';
import {ActivatedRoute,RouterLink} from '@angular/router';
import {httpResource} from '@angular/common/http';
import {DatePipe} from '@angular/common';
import {t} from './i18n';

interface Article {
 title:string;body:string;author:string;email:string|null;published:string|null;
 files:{id:string;name:string;type:string;size:number}[];
}

@Component({
 imports:[MatButtonModule,AuthorContact,RouterLink,DatePipe],
 template:`
 <a mat-button routerLink="/" class="back">{{t('← ホーム')}}</a>
 @if(article.error() || (article.hasValue() && !article.value().length)){
   <p role="alert">{{t('お知らせを取得できません。')}}</p>
 }@else if(article.hasValue()){
   @let notice=article.value()[0];
   <article class="panel">
    <span class="eyebrow">{{t('お知らせ')}}</span>
    <h1>{{notice.title}}</h1>
    <div class="muted"><author-contact [name]="notice.author" [email]="notice.email"/> · {{notice.published|date:'yyyy/MM/dd HH:mm':'+0900'}}</div>
    <p>{{notice.body}}</p>
    @if(notice.files.length){<h2>{{t('添付ファイル')}} ({{notice.files.length}})</h2>}
    @for(file of notice.files;track file.id){
      @let url=base+'/files/'+file.id;
      <section>
       @if(file.type.startsWith('image/')){<img [src]="url" [alt]="file.name" loading="lazy">}
       @if(file.type.startsWith('video/')){<video [src]="url" controls playsinline preload="none" [attr.aria-label]="file.name"></video>}
       <a [href]="url+'?save=true'" download>{{file.name}} · {{kb(file.size)}} KB · {{t('ダウンロード')}}</a>
      </section>
    }
   </article>
 }@else{<p role="status">{{t('読み込み中…')}}</p>}
 `,
 styles:`
 article{max-width:900px;margin:18px auto;overflow-wrap:anywhere}
 p{white-space:pre-wrap;line-height:1.85;margin:28px 0}
 section{padding:16px 0;border-top:1px solid #d9e3eb}
 video,img{display:block;max-width:100%;max-height:65vh;margin:0 auto 16px;border-radius:9px}
 `
})
export class AnnouncementPage {
 readonly t=t;
 readonly base='/api/announcements/'+encodeURIComponent(inject(ActivatedRoute).snapshot.paramMap.get('code')!);
 readonly article=httpResource<Article[]>(()=>this.base);
 kb(bytes:number){return Math.ceil(bytes/1024);}
}
