import { Routes } from '@angular/router';

export const routes: Routes = [
 ...['attendance-approval','payroll','salary-management'].map((path,i)=>({path,data:{area:['review','lines','salary'][i]},loadComponent:()=>import('./payroll').then(m=>m.Payroll)})),
 {path:'',loadComponent:()=>import('./home').then(m=>m.Home)},
 {path:'announcements/:code',loadComponent:()=>import('./announcement').then(m=>m.AnnouncementPage)},
 {path:'accounts',loadComponent:()=>import('./accounts').then(m=>m.Accounts)},
 ...['partners','employees','departments','items','warehouses'].map(path=>({path,loadComponent:()=>import('./directory').then(m=>m.Directory)})),
 ...['orders','purchases'].map(path=>({path,loadComponent:()=>import('./orders').then(m=>m.OrdersPage)})),
 {path:'production',loadComponent:()=>import('./production').then(m=>m.Production)},
 ...['inventory','movements'].map(path=>({path,loadComponent:()=>import('./inventory').then(m=>m.Inventory)})),
 {path:'attendance',loadComponent:()=>import('./attendance').then(m=>m.Attendance)},
 {path:'reports',loadComponent:()=>import('./reports').then(m=>m.Reports)},
 {path:'leave',loadComponent:()=>import('./leave').then(m=>m.LeavePage)},
 {path:'**',redirectTo:''}
];
