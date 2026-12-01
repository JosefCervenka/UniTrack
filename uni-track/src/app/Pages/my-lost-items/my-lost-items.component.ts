import {Component, inject, OnInit, signal} from '@angular/core';
import {DatePipe} from '@angular/common';
import {RouterLink} from '@angular/router';
import {MatButtonModule} from '@angular/material/button';
import {MatCardModule} from '@angular/material/card';
import {ApiValidationError} from '../../Models/error-model';
import {ReadLostItem} from '../../Models/read-lost-item';
import {LostItemServiceService} from '../../Services/lost-item-service.service';

const PAGE_SIZE = 12;

@Component({
  selector: 'app-my-lost-items',
  standalone: true,
  imports: [DatePipe, RouterLink, MatButtonModule, MatCardModule],
  templateUrl: './my-lost-items.component.html',
  styleUrl: './my-lost-items.component.scss'
})
export class MyLostItemsComponent implements OnInit {
  private readonly lostItemService = inject(LostItemServiceService);

  readonly items = signal<ReadLostItem[]>([]);
  readonly errors = signal<ApiValidationError[]>([]);
  readonly loading = signal(false);
  readonly hasLoaded = signal(false);
  readonly hasMore = signal(false);
  readonly unavailablePictures = signal<ReadonlySet<string>>(new Set());
  readonly pendingDeleteId = signal<string | null>(null);
  readonly deletingItemId = signal<string | null>(null);
  readonly returningItemId = signal<string | null>(null);
  private offset = 0;

  ngOnInit(): void {
    void this.loadItems(false);
  }

  async loadMore(): Promise<void> {
    if (this.loading() || !this.hasMore()) {
      return;
    }

    await this.loadItems(true);
  }

  hidePicture(id: string): void {
    this.unavailablePictures.update(current => new Set(current).add(id));
  }

  confirmDelete(id: string): void {
    this.pendingDeleteId.set(id);
    this.errors.set([]);
  }

  cancelDelete(): void {
    if (!this.deletingItemId()) {
      this.pendingDeleteId.set(null);
    }
  }

  async deleteItem(id: string): Promise<void> {
    if (this.deletingItemId() || this.pendingDeleteId() !== id) {
      return;
    }

    this.deletingItemId.set(id);
    this.errors.set([]);

    try {
      const result = await this.lostItemService.delete(id);
      if (result) {
        this.errors.set(result);
        this.pendingDeleteId.set(null);
        return;
      }

      this.items.update(items => items.filter(item => item.id !== id));
      this.offset = Math.max(0, this.offset - 1);
      this.pendingDeleteId.set(null);
    } catch (error) {
      console.error('Could not delete lost item', error);
      this.errors.set([{
        field: '',
        message: 'Could not delete this item. Please try again.',
        errorCode: 0,
        state: null
      }]);
      this.pendingDeleteId.set(null);
    } finally {
      this.deletingItemId.set(null);
    }
  }

  async returnItem(id: string): Promise<void> {
    if (this.returningItemId()) {
      return;
    }

    this.returningItemId.set(id);
    this.errors.set([]);

    try {
      const result = await this.lostItemService.returnItem(id);
      if (result) {
        this.errors.set(result);
        return;
      }

      this.items.update(items => items.filter(item => item.id !== id));
      this.offset = Math.max(0, this.offset - 1);
    } catch (error) {
      console.error('Could not mark lost item as returned', error);
      this.errors.set([{
        field: '',
        message: 'Could not mark this item as returned. Please try again.',
        errorCode: 0,
        state: null
      }]);
    } finally {
      this.returningItemId.set(null);
    }
  }

  private async loadItems(append: boolean): Promise<void> {
    this.loading.set(true);
    this.errors.set([]);

    try {
      const result = await this.lostItemService.getMine(this.offset, PAGE_SIZE);
      if (this.isValidationErrors(result)) {
        this.errors.set(result);
        this.hasMore.set(false);
        return;
      }

      this.items.update(current => append ? [...current, ...result] : result);
      this.offset += result.length;
      this.hasMore.set(result.length === PAGE_SIZE);
    } catch (error) {
      console.error('Could not load your lost items', error);
      this.errors.set([{
        field: '',
        message: 'Could not load your items. Please try again.',
        errorCode: 0,
        state: null
      }]);
      this.hasMore.set(false);
    } finally {
      this.hasLoaded.set(true);
      this.loading.set(false);
    }
  }

  private isValidationErrors(result: ReadLostItem[] | ApiValidationError[]): result is ApiValidationError[] {
    return result.length > 0 && 'message' in result[0];
  }
}
