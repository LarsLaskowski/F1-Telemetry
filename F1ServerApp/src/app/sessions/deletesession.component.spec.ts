import { TestBed, ComponentFixture } from '@angular/core/testing';
import { HttpClient, provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { MAT_DIALOG_DATA, MatDialogRef } from '@angular/material/dialog';

import { SessionViewData } from '../data/sessionviewdata';
import { NotificationService } from '../services/notification.service';
import { DeleteSessionComponent, DeleteSessionDialogData } from './deletesession.component';

// Dialog reference recording the results the dialog was closed with
class FakeDialogRef
{
  public readonly closedWith: unknown[] = [];

  public close(dialogResult?: unknown): void
  {
    this.closedWith.push(dialogResult);
  }
}

// Notification service recording the error messages instead of opening a snack bar
class FakeNotificationService
{
  public readonly errors: string[] = [];

  public showError(message: string): void
  {
    this.errors.push(message);
  }
}

const notDeletedMessage = 'The session was not deleted. Check the session code and try again.';

describe('DeleteSessionComponent', () =>
{
  let fixture: ComponentFixture<DeleteSessionComponent>;
  let httpTesting: HttpTestingController;
  let dialogRef: FakeDialogRef;

  beforeEach(async () =>
  {
    dialogRef = new FakeDialogRef();

    const session = new SessionViewData(undefined as unknown as HttpClient, '');

    session.track = 'Monza';
    session.sessionType = 'Race';
    session.gameVersion = 'F1 25';

    const dialogData: DeleteSessionDialogData = { sessionId: 5, sessionData: session };

    TestBed.configureTestingModule(
    {
      imports: [DeleteSessionComponent],
      providers: [
        provideHttpClient(),
        provideHttpClientTesting(),
        { provide: 'BASE_URL', useValue: 'http://server/' },
        { provide: MAT_DIALOG_DATA, useValue: dialogData },
        { provide: MatDialogRef, useValue: dialogRef },
        { provide: NotificationService, useClass: FakeNotificationService }
      ]
    });

    fixture = TestBed.createComponent(DeleteSessionComponent);
    httpTesting = TestBed.inject(HttpTestingController);

    fixture.detectChanges();
    await fixture.whenStable();
  });

  afterEach(() =>
  {
    httpTesting.verify();
  });

  // Root element of the dialog
  function getRoot(): HTMLElement
  {
    return fixture.nativeElement as HTMLElement;
  }

  // Input field of the session code
  function getInput(): HTMLInputElement
  {
    return getRoot().querySelector('input') as HTMLInputElement;
  }

  // Button that starts the delete
  function getDeleteButton(): HTMLButtonElement
  {
    return Array.from(getRoot().querySelectorAll('button')).find(button => button.textContent?.trim() === 'Delete') as HTMLButtonElement;
  }

  // Types a text into the session code field the way a user does
  function type(text: string): void
  {
    const input = getInput();

    input.value = text;
    input.dispatchEvent(new Event('input'));
    fixture.detectChanges();
  }

  // Is the delete button enabled after the text was typed?
  function isDeleteEnabledFor(text: string): boolean
  {
    type(text);

    return getDeleteButton().disabled === false;
  }

  // Is the message of a session that was not deleted shown as text of its own element?
  function isNotDeletedMessageShown(): boolean
  {
    return Array.from(getRoot().querySelectorAll('*')).some(element => element.children.length === 0 && element.textContent?.trim() === notDeletedMessage);
  }

  // Types the code, starts the delete and returns the pending request
  function deleteWith(text: string)
  {
    type(text);
    getDeleteButton().click();
    fixture.detectChanges();

    return httpTesting.expectOne(request => request.method === 'DELETE');
  }

  // AC2
  it('enables delete only for digits', () =>
  {
    const inputs = ['', '   ', '12a', '-12', '1.5', '1e5', '123456789012345678901', '7', ' 123 ', '12345678901234567890'];

    const enabledStates = inputs.map(isDeleteEnabledFor);

    expect(getInput().type).toBe('text');
    expect(enabledStates).toEqual([false, false, false, false, false, false, false, true, true, true]);

    const request = deleteWith('42');

    expect(getDeleteButton().disabled).toBe(true);

    request.flush(false);
  });

  // AC2
  it('sends the typed code as text', () =>
  {
    const request = deleteWith(' 9007199254740993 ');

    expect(request.request.url).toBe('http://server/api/sessions/deletesession/5/9007199254740993');

    request.flush(true);
  });

  // AC3
  it('shows the message and stays open when nothing was deleted', () =>
  {
    expect(isNotDeletedMessageShown()).toBe(false);

    deleteWith('42').flush(false);
    fixture.detectChanges();

    expect(dialogRef.closedWith).toEqual([]);
    expect(isNotDeletedMessageShown()).toBe(true);

    const nextRequest = deleteWith('43');

    expect(isNotDeletedMessageShown()).toBe(false);

    nextRequest.flush(true);
  });

  // AC3
  it('closes with true when deleted', () =>
  {
    deleteWith('42').flush(true);
    fixture.detectChanges();

    expect(dialogRef.closedWith).toEqual([true]);
    expect(isNotDeletedMessageShown()).toBe(false);
  });

  // AC3
  it('shows the error notification and stays open when the request fails', () =>
  {
    const notificationService = TestBed.inject(NotificationService) as unknown as FakeNotificationService;
    const consoleError = vi.spyOn(console, 'error').mockImplementation(() => undefined);

    deleteWith('42').flush('Server error', { status: 500, statusText: 'Internal Server Error' });
    fixture.detectChanges();

    consoleError.mockRestore();

    expect(notificationService.errors).toEqual(['Failed to delete session.']);
    expect(dialogRef.closedWith).toEqual([]);
    expect(isNotDeletedMessageShown()).toBe(false);
    expect(getDeleteButton().disabled).toBe(false);
  });
});
