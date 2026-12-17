import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Home } from './home';

function setup() {
  TestBed.configureTestingModule({providers: [provideHttpClient(), provideHttpClientTesting()]});
  const fixture = TestBed.createComponent(Home);
  fixture.detectChanges();
  const request = TestBed.inject(HttpTestingController).expectOne('/api/modules');
  expect(request.request.method).toBe('GET');
  return {fixture, request};
}

it('filters modules and restores all entries for whitespace', async () => {
  const {fixture, request} = setup();
  request.flush([{name:'製造管理',category:'生産',description:'工程'}]);
  await fixture.whenStable();
  const app = fixture.componentInstance;
  for (const term of ['', ' 製造 ', '生産', '工程', '  ']) {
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
  expect(fixture.nativeElement.textContent).toContain('再試行');
});
