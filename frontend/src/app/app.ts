import { Component, OnInit, inject } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { GuestSessionService } from './core/services/guest-session.service';
import { ThemeService } from './core/services/theme.service';

@Component({
  selector: 'app-root',
  standalone: true,
  imports: [RouterOutlet, RouterLink, RouterLinkActive],
  templateUrl: './app.html',
  styleUrl: './app.scss'
})
export class App implements OnInit {
  protected readonly guestSession = inject(GuestSessionService);
  protected readonly theme = inject(ThemeService);

  ngOnInit(): void {
    this.guestSession.validateSession().subscribe();
  }
}
