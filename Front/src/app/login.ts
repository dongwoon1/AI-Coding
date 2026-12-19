import { t } from './i18n';
import { Component, inject, signal } from '@angular/core';

import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { Session } from './session';

@Component({
 selector: 'portal-login',
 imports: [ReactiveFormsModule, MatButtonModule, MatFormFieldModule, MatInputModule],
 templateUrl: './login.html',
 styleUrl: './login.css'
})
export class Login {
 readonly t=t;
 readonly session = inject(Session);
 private readonly http = inject(HttpClient);
 readonly busy = signal(false);
 readonly error = signal('');
 readonly form = new FormGroup({
    login: new FormControl('', {nonNullable:true, validators:[Validators.required,Validators.maxLength(64)]}),
    password: new FormControl('', {nonNullable:true, validators:[Validators.required,Validators.maxLength(128)]})
 });
 submit(){
    if(this.busy() || this.form.invalid) return;
    this.busy.set(true);
    this.error.set('');
    this.http.post('/api/login',this.form.getRawValue()).subscribe({
       next:()=>{this.form.reset();this.busy.set(false);this.session.profile.reload();},
       error:(e:HttpErrorResponse)=>{
         this.busy.set(false);
         this.form.controls.password.reset();
         this.error.set(e.status===401?t('IDまたはパスワードが正しくありません。'):
           e.status===429?t('試行回数が上限に達しました。1分後にお試しください。'):t('ログインできませんでした。接続を確認してください。'));
       }
    });
 }
}
