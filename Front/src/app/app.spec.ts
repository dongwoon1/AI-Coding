import {t} from './i18n';
import { TestBed } from '@angular/core/testing';
import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { provideRouter } from '@angular/router';
import { portalInterceptor } from './session';
import { Login } from './login';

it('requires credentials and handles a login failure', async ()=>{
 TestBed.configureTestingModule({providers:[provideRouter([]),provideHttpClient(withInterceptors([portalInterceptor])),provideHttpClientTesting()]});
 const fixture=TestBed.createComponent(Login);
 const http=TestBed.inject(HttpTestingController);
 fixture.detectChanges();
 http.expectOne('/api/session').flush(null);
 await fixture.whenStable();
 const app=fixture.componentInstance;
 app.submit();
 http.expectNone('/api/login');
 app.form.setValue({login:'unknown',password:'bad'});
 app.submit();
 const request=http.expectOne('/api/login');
 expect(request.request.headers.get('X-Portal-Request')).toBe('1');
 request.flush(null,{status:401,statusText:'Unauthorized'});
 expect(app.error()).toContain(t('IDまたはパスワードが正しくありません。'));
 http.verify();
});
