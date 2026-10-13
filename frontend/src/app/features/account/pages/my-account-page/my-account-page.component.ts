import { NgIf } from '@angular/common';
import { Component, inject, signal } from '@angular/core';
import { AbstractControl, FormBuilder, ReactiveFormsModule, ValidationErrors, Validators } from '@angular/forms';
import { finalize } from 'rxjs';
import { AuthService } from '../../../../core/auth/auth.service';
import { ToastService } from '../../../../shared/feedback/toast.service';
import { getApiErrorMessage } from '../../../purchase-requests/services/api-error';

function matchingPasswords(control: AbstractControl): ValidationErrors | null {
  const newPassword = control.get('newPassword')?.value;
  const confirmation = control.get('confirmation')?.value;
  return newPassword && confirmation && newPassword !== confirmation
    ? { passwordMismatch: true }
    : null;
}

@Component({
  selector: 'app-my-account-page',
  standalone: true,
  imports: [NgIf, ReactiveFormsModule],
  templateUrl: './my-account-page.component.html',
  styleUrl: './my-account-page.component.css'
})
export class MyAccountPageComponent {
  private readonly authService = inject(AuthService);
  private readonly fb = inject(FormBuilder);
  private readonly toast = inject(ToastService);

  readonly saving = signal(false);
  readonly showCurrent = signal(false);
  readonly showNew = signal(false);
  readonly showConfirmation = signal(false);

  readonly form = this.fb.nonNullable.group({
    currentPassword: ['', [Validators.required]],
    newPassword: ['', [Validators.required, Validators.minLength(8)]],
    confirmation: ['', [Validators.required]]
  }, { validators: matchingPasswords });

  get user() {
    return this.authService.getCurrentUser();
  }

  changePassword(): void {
    if (this.form.invalid || this.saving()) {
      this.form.markAllAsTouched();
      return;
    }

    const value = this.form.getRawValue();
    this.saving.set(true);

    this.authService.changePassword({
      currentPassword: value.currentPassword,
      newPassword: value.newPassword
    }).pipe(finalize(() => this.saving.set(false))).subscribe({
      next: () => {
        this.form.reset({ currentPassword: '', newPassword: '', confirmation: '' });
        this.toast.success('Senha alterada com sucesso.');
      },
      error: (error) => this.toast.error(getApiErrorMessage(error))
    });
  }
}
