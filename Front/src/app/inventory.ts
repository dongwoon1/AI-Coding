import {ListState,ListControls} from './list-controls';
import { t } from './i18n';
import {Component, inject, signal} from '@angular/core';
import {DatePipe,DecimalPipe} from '@angular/common';
import {httpResource} from '@angular/common/http';
import {RouterLink,ActivatedRoute} from '@angular/router';
import {ReactiveFormsModule,FormControl} from '@angular/forms';
import {MatButtonModule} from '@angular/material/button';
import {MatFormFieldModule} from '@angular/material/form-field';
import {MatInputModule} from '@angular/material/input';
import {Session} from './session';
import {Movement} from './movement';

interface Stock {
  id?:string;heat?:string;material?:string;counterpart?:string;item:string;name:string;location:string;warehouse:string;quantity:number;threshold:number|null;unit:string;total:number;
  delta:number;balance:number;posted:string;reason:string;employee:string;reference?:string;line?:number;job?:string;
}

@Component({
 imports:[ListControls,DatePipe,DecimalPipe,ReactiveFormsModule,MatButtonModule,MatFormFieldModule,MatInputModule,RouterLink,Movement],
 templateUrl:'./inventory.html'
})
export class Inventory {
 readonly t=t;
 readonly listState=new ListState();
 readonly history=inject(ActivatedRoute).snapshot.routeConfig?.path==='movements';
 readonly session=inject(Session);
 readonly page=this.listState.page;
 readonly search=new FormControl('',{nonNullable:true});
 readonly low=signal(false);
 readonly term=signal('');
 constructor(){
   const term=inject(ActivatedRoute).snapshot.queryParamMap.get('q');
   if(term){this.term.set(term);this.search.setValue(term);}
 }
 readonly open=signal(false);
 readonly message=signal('');
 readonly rows=httpResource<Stock[]>(()=>'/api/'+(this.history?'movements':'inventory')+'?page='+this.page()+this.listState.params()+'&q='+encodeURIComponent(this.term())+(this.history?'':'&low='+this.low()));
 apply(){this.page.set(1);this.term.set(this.search.value.trim());this.rows.reload();}
 posted(balance:number){this.message.set(t('在庫を更新しました。反映後の数量：')+balance);this.open.set(false);this.apply();}
}
