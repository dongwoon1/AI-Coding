import { Component, inject, signal } from '@angular/core';
import { Router, RouterLink, RouterOutlet } from '@angular/router';
import { HttpClient, HttpErrorResponse } from '@angular/common/http';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { Session } from './session';

@Component({
 selector: 'app-root',
 imports: [RouterOutlet, RouterLink, ReactiveFormsModule, MatButtonModule, MatFormFieldModule, MatInputModule],
 templateUrl: './app.html',
 styleUrl: './app.css'
})
export class App {
 readonly session = inject(Session);
 private readonly http = inject(HttpClient);
 private readonly router = inject(Router);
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
         this.error.set(e.status===401?'IDまたはパスワードが正しくありません。':
           e.status===429?'試行回数が上限に達しました。1分後にお試しください。':'ログインできませんでした。接続を確認してください。');
       }
    });
 }
 logout(){
    this.http.post('/api/logout',{}).subscribe({
      next:()=>{this.error.set('');this.session.profile.reload();void this.router.navigateByUrl('/');},
      error:()=>this.error.set('ログアウトできませんでした。もう一度お試しください。')
    });
 }
}
