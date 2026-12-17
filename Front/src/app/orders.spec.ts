import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting } from '@angular/common/http/testing';
import { provideRouter } from '@angular/router';
import { RouterTestingHarness } from '@angular/router/testing';
import { OrdersPage } from './orders';

it('keeps a required line, rejects excessive precision and selects purchase mode',async()=>{
 TestBed.configureTestingModule({providers:[provideRouter([{path:'purchases',component:OrdersPage}]),provideHttpClient(),provideHttpClientTesting()]});
 const harness=await RouterTestingHarness.create();
 const page=await harness.navigateByUrl('/purchases',OrdersPage);
 expect(page.kind).toBe('purchase');
 page.create();
 page.removeLine(0);
 expect(page.form.controls.lines.length).toBe(1);
 page.form.patchValue({code:'B12',partner:'P01',lines:[{item:'I01',quantity:1.2345,unitPrice:4}]});
 expect(page.form.valid).toBe(false);
 page.form.controls.lines.at(0).patchValue({quantity:1.234,unitPrice:2.01});
 expect(page.form.valid).toBe(true);
 page.addLine();
 expect(page.form.valid).toBe(false);
 page.removeLine(1);
 expect(page.form.valid).toBe(true);
});
