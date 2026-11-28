import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting, HttpTestingController } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter, Router } from '@angular/router';
import { App } from './app';
import { routes } from './app.routes';
import { ToastService } from './core/services/toast.service';

describe('App', () => {
  beforeEach(async () => {
    await TestBed.configureTestingModule({
      imports: [App],
      providers: [provideRouter(routes), provideHttpClient(), provideHttpClientTesting()],
    }).compileComponents();
  });

  it('renders the shell with primary navigation', async () => {
    const fixture = TestBed.createComponent(App);
    await TestBed.inject(Router).navigateByUrl('/');
    await fixture.whenStable();
    const el = fixture.nativeElement as HTMLElement;
    const links = Array.from(el.querySelectorAll('nav a')).map(a => a.textContent?.trim());
    expect(links).toEqual(['Dashboard', 'My Tasks', 'Daily Notes', 'Blockers', 'Daily Summary', 'Weekly Reports', 'AI Assistant']);
    TestBed.inject(HttpTestingController).match(() => true); // drain polling requests
  });
});

describe('ToastService', () => {
  it('adds and dismisses toasts', () => {
    const svc = TestBed.inject(ToastService);
    svc.success('Saved');
    expect(svc.toasts().length).toBe(1);
    svc.dismiss(svc.toasts()[0].id);
    expect(svc.toasts().length).toBe(0);
  });
});
