import {CalendarButton} from './calendar-button';
import {ListState,ListControls} from './list-controls';
import { t,language } from './i18n';
import {Component,computed,signal} from '@angular/core';
import {httpResource} from '@angular/common/http';
import {RouterLink} from '@angular/router';
import {FormControl,ReactiveFormsModule,Validators} from '@angular/forms';
import {MatButtonModule} from '@angular/material/button';
import {MatFormFieldModule} from '@angular/material/form-field';
import {MatInputModule} from '@angular/material/input';
import {tokyoDate} from './dates';
import {amountText,scaledAmount} from './money';

interface Values {sold:string;bought:string;unshipped:string;inbound:string}
interface Day extends Values {day:string;sales:number;purchases:number}
interface Partner extends Values {code:string;name:string;orders:number}

@Component({
 imports:[CalendarButton,ListControls,ReactiveFormsModule,RouterLink,MatButtonModule,MatFormFieldModule,MatInputModule],
 templateUrl:'./reports.html',
 styleUrl:'./reports.css'
})
export class Reports {
 readonly t=t;
 readonly listState=new ListState();
 readonly language=language;
 readonly month=signal(tokyoDate().slice(0,7));
 readonly period=new FormControl(this.month(),{nonNullable:true,validators:[Validators.required,Validators.pattern(/^\d{4}-(0[1-9]|1[0-2])$/)]});
 readonly tab=signal<'daily'|'partners'>('daily');
 readonly daily=httpResource<Day[]>(()=>'/api/reports/daily?month='+this.month());
 readonly partners=httpResource<Partner[]>(()=>this.tab()==='partners'?'/api/reports/partners?month='+this.month():undefined);
 readonly money=(n:string)=>amountText(scaledAmount(n));
 readonly rows=computed(()=>this.daily.hasValue()?this.daily.value():[]);
 readonly totals=computed(()=>{
    const keys=['sold','bought','unshipped','inbound'] as const;
    return keys.map((key,index)=>({
        label:[t('受注額'),t('発注額'),t('未出荷額'),t('未入荷額')][index],
        value:amountText(this.rows().reduce((total,row)=>total+scaledAmount(row[key]),0n))
    }));
 });
 readonly max=computed(()=>Math.max(1,...this.rows().map(row=>Math.max(+row.sold,+row.bought))));
 apply(){
    if(this.period.invalid)return;
    this.listState.page.set(1);this.month.set(this.period.value);this.daily.reload();this.partners.reload();
 }
 print(){window.print();}
}
