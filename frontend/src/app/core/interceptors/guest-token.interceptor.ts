import { HttpInterceptorFn } from '@angular/common/http';
import { inject } from '@angular/core';
import { GuestSessionService } from '../services/guest-session.service';

export const guestTokenInterceptor: HttpInterceptorFn = (req, next) => {
  const guestSession = inject(GuestSessionService);
  const token = guestSession.getToken();

  const cloned = req.clone({
    withCredentials: true,
    ...(token ? { setHeaders: { 'X-Guest-Token': token } } : {})
  });

  return next(cloned);
};
