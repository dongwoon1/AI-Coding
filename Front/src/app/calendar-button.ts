import {Component,input} from '@angular/core';
import {MatDatepickerModule} from '@angular/material/datepicker';
import {MAT_DATE_LOCALE,provideNativeDateAdapter} from '@angular/material/core';
import {locale,t} from './i18n';

// Preserve native segmented keyboard entry and ISO strings in reactive forms.
// Use a separate Material calendar input so the date adapter never converts a date to UTC.
@Component({
 selector:'calendar-button',
 imports:[MatDatepickerModule],
 providers:[provideNativeDateAdapter(),{provide:MAT_DATE_LOCALE,useValue:locale}],
 template:`
  <input tabindex="-1" aria-hidden="true" class="anchor" [matDatepicker]="picker"
    [min]="min" [max]="max" [value]="current" (dateChange)="choose($event.value)">
  <mat-datepicker-toggle [for]="picker" [attr.aria-label]="t('日付')" (pointerdown)="sync()" (focusin)="sync()"/>
  <mat-datepicker #picker [startView]="month()?'year':'month'" [startAt]="current"
    (opened)="sync()" (monthSelected)="month() && chooseMonth($event,picker)"/>
 `,
 styles:`
 :host{display:inline-flex;position:relative;vertical-align:middle}
 .anchor{position:absolute;inset:0;pointer-events:none;width:1px;height:1px;opacity:0}
 `
})
export class CalendarButton {
 readonly t=t;
 readonly field=input.required<HTMLInputElement>();
 readonly month=input(false);
 readonly min=new Date(1900,0,1);
 readonly max=new Date(9998,11,31);
 current:Date|null=null;
 sync(){
   const parts=this.field().value.split('-').map(Number);
   this.current=parts.length>=2?new Date(parts[0],parts[1]-1,parts[2]??1):null;
 }
 chooseMonth(date:Date,picker:{close():void}){this.choose(date);picker.close();}
 choose(date:Date|null){
   if(!date)return;
   const pad=(n:number)=>String(n).padStart(2,'0');
   const field=this.field();
   field.value=date.getFullYear()+'-'+pad(date.getMonth()+1)+(this.month()?'':'-'+pad(date.getDate()));
   field.dispatchEvent(new Event('input',{bubbles:true}));
   field.dispatchEvent(new Event('change',{bubbles:true}));
   this.current=date;
 }
}
