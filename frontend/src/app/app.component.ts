import { Component }  from '@angular/core';
import { RouterOutlet } from '@angular/router';

@Component({
  selector:   'rfx-root',
  standalone: true,
  imports:    [RouterOutlet],
  template:   `<router-outlet />`,
  styles:     []
})
export class AppComponent {
  title = 'Rfx';
}
