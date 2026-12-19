import {Component,input,computed} from '@angular/core';
import {t} from './i18n';

@Component({
 selector:'author-contact',
 template:`
 @if(address()){
   <button type="button" class="author" aria-haspopup="dialog"
     (click)="$event.preventDefault();$event.stopPropagation();contact.showModal()">{{name()}}</button>
   <dialog #contact [attr.aria-label]="name()" (click)="$event.stopPropagation();$event.target===contact && contact.close()">
    <div>
     <strong>{{name()}}</strong>
     <button type="button" class="close" [attr.aria-label]="t('閉じる')" (click)="contact.close()">×</button>
     <a [href]="'mailto:'+address()" (click)="contact.close()">{{address()}}</a>
    </div>
   </dialog>
 }@else{ {{name()}} }
 `,
 styles:`
 button{color:#086859;background:none;border:0;font:inherit;cursor:pointer;padding:0}
 .author{text-decoration:underline;text-underline-offset:3px}
 dialog{border:1px solid #cadde5;border-radius:14px;padding:0;max-width:min(340px,90vw);color:#153047;box-shadow:0 12px 45px #11273930}
 dialog::backdrop{background:#10283a55}
 div{padding:16px 20px;display:grid;grid-template-columns:1fr auto;align-items:center;gap:8px 16px;overflow-wrap:anywhere}
 .close{font-size:22px;width:28px;line-height:28px}
 a{grid-column:1/-1;color:#086859;overflow-wrap:anywhere}
 `
})
export class AuthorContact {
 readonly t=t;
 readonly name=input.required<string>();
 readonly email=input<string|null>();
 readonly address=computed(()=>{
   const email=this.email()?.trim()??'';
   return /^[A-Za-z0-9._+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}$/.test(email)?email:'';
 });
}
