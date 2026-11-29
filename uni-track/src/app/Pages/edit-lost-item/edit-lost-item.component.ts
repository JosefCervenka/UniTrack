import {Component, computed, inject, OnInit, signal} from '@angular/core';
import {FormsModule} from '@angular/forms';
import {ActivatedRoute, Router, RouterLink} from '@angular/router';
import {MatButtonModule} from '@angular/material/button';
import {MatCardModule} from '@angular/material/card';
import {MatFormFieldModule} from '@angular/material/form-field';
import {MatInputModule} from '@angular/material/input';
import {StatusDropdownComponent} from '../../Components/status-dropdown/status-dropdown.component';
import {ApiValidationError} from '../../Models/error-model';
import {ReadLostItem} from '../../Models/read-lost-item';
import {UpdateLostItem} from '../../Models/update-lost-item';
import {LostItemServiceService} from '../../Services/lost-item-service.service';

const ITEM_FIELDS: (keyof UpdateLostItem)[] = ['name', 'description', 'lostLocation', 'statusId'];
const MAX_IMAGE_SIZE = 5 * 1024 * 1024;

@Component({
  selector: 'app-edit-lost-item',
  standalone: true,
  imports: [FormsModule, RouterLink, MatButtonModule, MatCardModule, MatFormFieldModule, MatInputModule, StatusDropdownComponent],
  templateUrl: './edit-lost-item.component.html',
  styleUrl: './edit-lost-item.component.scss'
})
export class EditLostItemComponent implements OnInit {
  private readonly lostItemService = inject(LostItemServiceService);
  private readonly route = inject(ActivatedRoute);
  private readonly router = inject(Router);

  readonly model: UpdateLostItem = {
    id: '',
    name: '',
    description: '',
    lostLocation: '',
    statusId: 1
  };
  readonly errors = signal<ApiValidationError[]>([]);
  readonly loading = signal(true);
  readonly submitting = signal(false);
  readonly item = signal<ReadLostItem | null>(null);
  readonly generalError = computed(() =>
    this.errors().find(error => !ITEM_FIELDS.some(field => field.toLowerCase() === error.field.toLowerCase()))?.message
  );
  imageName = '';

  ngOnInit(): void {
    void this.loadItem();
  }

  fieldError(fieldName: string): string | undefined {
    return this.errors().find(error => error.field.toLowerCase() === fieldName.toLowerCase())?.message;
  }

  async onImageSelected(event: Event): Promise<void> {
    this.errors.update(errors => errors.filter(error => error.field.toLowerCase() !== 'image'));
    this.model.image = null;
    this.imageName = '';

    const input = event.target as HTMLInputElement;
    const file = input.files?.[0];
    if (!file) {
      return;
    }

    if (!file.type.startsWith('image/')) {
      this.setImageError('Please select an image file.');
      input.value = '';
      return;
    }

    if (file.size > MAX_IMAGE_SIZE) {
      this.setImageError('Image size must not exceed 5 MB.');
      input.value = '';
      return;
    }

    try {
      this.model.image = await this.readImageAsBase64(file);
      this.imageName = file.name;
    } catch (error) {
      console.error('Could not read selected image', error);
      this.setImageError('Could not read the selected image.');
      input.value = '';
    }
  }

  async onSubmit(): Promise<void> {
    if (this.submitting() || !this.item()) {
      return;
    }

    this.errors.set([]);
    this.submitting.set(true);

    try {
      const result = await this.lostItemService.update(this.model);
      if (result) {
        this.errors.set(result);
        return;
      }

      await this.router.navigate(['/my-lost-items']);
    } catch (error) {
      console.error('Could not update lost item', error);
      this.errors.set([{
        field: '',
        message: 'Could not update the lost item. Please try again.',
        errorCode: 0,
        state: null
      }]);
    } finally {
      this.submitting.set(false);
    }
  }

  private async loadItem(): Promise<void> {
    const id = this.route.snapshot.paramMap.get('id');
    if (!id) {
      this.errors.set([{
        field: '',
        message: 'No item was selected to edit.',
        errorCode: 400,
        state: null
      }]);
      this.loading.set(false);
      return;
    }

    try {
      const result = await this.lostItemService.getMineById(id);
      if (this.isValidationErrors(result)) {
        this.errors.set(result);
        return;
      }

      this.item.set(result);
      this.model.id = result.id;
      this.model.name = result.name;
      this.model.description = result.description;
      this.model.lostLocation = result.lostLocation ?? '';
      this.model.statusId = result.statusId;
    } catch (error) {
      console.error('Could not load lost item for editing', error);
      this.errors.set([{
        field: '',
        message: 'Could not load this item. Please try again.',
        errorCode: 0,
        state: null
      }]);
    } finally {
      this.loading.set(false);
    }
  }

  private readImageAsBase64(file: File): Promise<string> {
    return new Promise((resolve, reject) => {
      const reader = new FileReader();
      reader.onload = () => {
        if (typeof reader.result !== 'string') {
          reject(new Error('Unexpected image data.'));
          return;
        }

        const base64 = reader.result.split(',')[1];
        if (!base64) {
          reject(new Error('Image data is empty.'));
          return;
        }
        resolve(base64);
      };
      reader.onerror = () => reject(reader.error ?? new Error('Image reading failed.'));
      reader.readAsDataURL(file);
    });
  }

  private setImageError(message: string): void {
    this.errors.update(errors => [
      ...errors,
      {field: 'image', message, errorCode: 400, state: null}
    ]);
  }

  private isValidationErrors(result: ReadLostItem | ApiValidationError[]): result is ApiValidationError[] {
    return Array.isArray(result);
  }
}
