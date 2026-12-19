import { effect, inject, Injectable } from '@angular/core';
import { httpResource, HttpInterceptorFn, HttpErrorResponse } from '@angular/common/http';
import { tap } from 'rxjs';

interface Profile { remainingMs?:number; login:string; employee:string; admin:boolean; pending:boolean; }
@Injectable({providedIn:'root'})
export class Session {
  get external(){return this.profile.value()?.employee==='SYSADMIN';}
  constructor(){
    effect(cleanup=>{
      const remaining=this.profile.hasValue()?this.profile.value()?.remainingMs:undefined;
      if(remaining==null)return;
      const deadline=Date.now()+remaining;
      const check=()=>{if(Date.now()>=deadline)this.profile.reload();};
      const timer=setTimeout(()=>this.profile.reload(),remaining+100);
      document.addEventListener('visibilitychange',check);
      cleanup(()=>{clearTimeout(timer);document.removeEventListener('visibilitychange',check);});
    });
  }
  readonly profile = httpResource<Profile|null>(()=>'/api/session');
}

export const portalInterceptor:HttpInterceptorFn=(req,next)=>{
  if(!req.url.startsWith('/api/')) return next(req);
  const session=inject(Session);
  const request = req.method==='GET'?req:req.clone({setHeaders:{'X-Portal-Request':'1'}});
  return next(request).pipe(tap({ error:(error:HttpErrorResponse)=>{
    if(error.status===401 && req.url!=='/api/login' && req.url!=='/api/session') session.profile.reload();
  }}));
};
