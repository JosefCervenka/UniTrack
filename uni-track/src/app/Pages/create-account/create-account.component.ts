import { Component, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatCardModule } from '@angular/material/card';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatInputModule } from '@angular/material/input';
import { Router } from '@angular/router';
import { CreateUser } from '../../Models/create-user';
import { ApiValidationError } from '../../Models/error-model';
import { UserServiceService } from '../../Services/user-service.service';

const FIELDS: (keyof CreateUser)[] = [
  'userName', 'givenName', 'surname', 'email', 'phoneNumber', 'password', 'passwordAgain'
];

@Component({
  selector: 'app-create-account',
  standalone: true,
  imports: [FormsModule, MatCardModule, MatFormFieldModule, MatInputModule, MatButtonModule],
  templateUrl: './create-account.component.html',
  styleUrl: './create-account.component.scss'
})
export class CreateAccountComponent {
  private readonly userService = inject(UserServiceService);
  private readonly router = inject(Router);

  model: CreateUser = {
    userName: '',
    givenName: '',
    surname: '',
    email: '',
    phoneNumber: '',
    password: '',
    passwordAgain: ''
  };

  errors = signal<ApiValidationError[]>([]);
  generalError = computed(() =>
    this.errors().find(
      e => !FIELDS.some(field => field.toLowerCase() === e.field.toLowerCase())
    )?.message
  );

  async onSubmit(): Promise<void> {
    this.errors.set([]);

    const result = await this.userService.createUser(this.model);

    if (result !== undefined) {
      this.errors.set(result);
      return;
    }

    await this.router.navigate(['/']);
  }

  fieldError(fieldName: string): string | undefined {
    return this.errors().find(e => e.field.toLowerCase() === fieldName.toLowerCase())?.message;
  }
}
