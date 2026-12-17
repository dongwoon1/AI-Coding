import { Component, computed } from '@angular/core';
import { httpResource } from '@angular/common/http';
import { toSignal } from '@angular/core/rxjs-interop';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';

interface PortalModule {
  category: string;
  name: string;
  description: string;
}

@Component({
  selector: 'portal-home',
  imports: [ReactiveFormsModule, MatButtonModule, MatFormFieldModule, MatInputModule],
  templateUrl: './home.html',
  styleUrl: './home.css',
})
export class Home {
  readonly modules = httpResource<PortalModule[]>(() => '/api/modules');
  readonly search = new FormControl('', { nonNullable: true });
  private readonly query = toSignal(this.search.valueChanges, { initialValue: '' });
  readonly results = computed(() => {
    const term = this.query().trim();
    return this.modules.hasValue()
      ? this.modules.value().filter(item =>
          [item.name, item.category, item.description].some(value => value.includes(term)))
      : [];
  });
}
