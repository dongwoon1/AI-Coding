import {CalendarButton} from './calendar-button';
import {ListState,ListControls,RemoveRecord} from './list-controls';
import { t } from './i18n';
import { Component,computed,inject,signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { httpResource } from '@angular/common/http';
import { FormBuilder,ReactiveFormsModule,Validators } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { tokyoDate } from './dates';
import { Session } from './session';
import { Punch } from './punch';
import type { Choice } from './directory';

interface Shift {key:string;name:string;started:string;ended:string|null;employee:string;seconds:number|null}

export function duration(seconds:number){
 const minutes=Math.floor(seconds/60);
 return Math.floor(minutes/60)+t('時間') + ' '+String(minutes%60).padStart(2,'0')+t('分');
}
@Component({
 imports:[CalendarButton,ListControls,RemoveRecord,DatePipe,MatButtonModule,MatInputModule,MatFormFieldModule,ReactiveFormsModule,RouterLink,Punch],
 templateUrl:'./attendance.html'
})
export class Attendance {
 readonly t=t;
 readonly listState=new ListState();
 readonly session=inject(Session);
 readonly duration=duration;
 readonly page=this.listState.page;
 readonly visible=computed(()=>this.history.hasValue()?this.listState.slice(this.history.value()):[]);
 readonly people=httpResource<Choice[]>(()=>this.session.profile.value()?.admin?'/api/choices/employees':undefined);
 readonly filters=inject(FormBuilder).nonNullable.group({
  month:[tokyoDate().slice(0,7),[Validators.required,Validators.pattern(/^\d{4}-(0[1-9]|1[0-2])$/)]],
  employee:''
 });
 readonly query=signal(this.filters.getRawValue());
 readonly history=httpResource<Shift[]>(()=>'/api/attendance?month='+this.query().month+'&employee='+encodeURIComponent(this.query().employee));
 readonly summary=computed(()=>{
    const rows=this.history.hasValue()?this.history.value():[];
    return {total:duration(rows.reduce((sum,r)=>sum+(r.seconds??0),0)),closed:rows.filter(r=>!!r.ended).length};
 });
 apply(){
   if(this.filters.invalid)return;
   this.page.set(1);this.query.set(this.filters.getRawValue());this.history.reload();
 }
 own(){this.filters.reset({month:tokyoDate().slice(0,7)});this.apply();}
}
