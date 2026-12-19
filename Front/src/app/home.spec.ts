import {t} from './i18n';
import {provideRouter} from '@angular/router';
import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Home } from './home';

function setup() {
  TestBed.configureTestingModule({providers: [provideRouter([]),provideHttpClient(), provideHttpClientTesting()]});
  const fixture = TestBed.createComponent(Home);
  fixture.detectChanges();
  const http=TestBed.inject(HttpTestingController);
  http.expectOne('/api/session').flush({admin:true});
  http.expectOne('/api/dashboard').flush([{sales:1,purchases:2,jobs:3,late:0}]);
  http.expectOne('/api/attendance/current').flush([]);
  http.expectOne('/api/announcements?page=1').flush([]);
  const request = TestBed.inject(HttpTestingController).expectOne('/api/modules');
  expect(request.request.method).toBe('GET');
  return {fixture, request};
}

it('filters modules and restores all entries for whitespace', async () => {
  const {fixture, request} = setup();
  request.flush([{id:3,name:'製造管理',category:'生産',description:'工程'}]);
  await fixture.whenStable();
  const app = fixture.componentInstance;
  for (const term of ['', ' '+t('製造管理')+' ', t('生産'), '工程', '  ']) {
    app.search.setValue(term);
    expect(app.results()).toHaveLength(1);
  }
  app.search.setValue('<script>');
  expect(app.results()).toHaveLength(0);
});

it('offers retry on server failure', async () => {
  const {fixture, request} = setup();
  request.flush(null, {status: 500, statusText: 'Error'});
  await fixture.whenStable();
  fixture.detectChanges();
  expect(fixture.nativeElement.textContent).toContain(t('再試行'));
});
