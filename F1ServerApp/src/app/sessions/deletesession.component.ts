import { ChangeDetectorRef, Component, Inject } from '@angular/core';
import { HttpClient } from '@angular/common/http';

import { SessionViewData } from '../data/sessionviewdata';
import { MatDialogRef, MAT_DIALOG_DATA, MatDialogActions, MatDialogClose, MatDialogContent } from '@angular/material/dialog';
import { MatProgressSpinner } from '@angular/material/progress-spinner';
import { MatFormField, MatHint, MatLabel, MatFormFieldModule } from '@angular/material/form-field';
import { FormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button'
import { MatInputModule } from '@angular/material/input';
import { NotificationService } from '../services/notification.service';

/**
 * Dialog data passed to {@link DeleteSessionComponent} via MAT_DIALOG_DATA.
 */
export interface DeleteSessionDialogData
{
  sessionId: number;
  sessionData: SessionViewData;
}

@Component(
{
  imports: [
    MatDialogContent,
    MatDialogActions,
    MatDialogClose,
    MatProgressSpinner,
    MatHint,
    MatLabel,
    MatFormFieldModule,
    MatFormField,
    MatInputModule,
    FormsModule,
    MatButtonModule
],
  selector: 'app-deletesession',
  templateUrl: './deletesession.component.html',
  styleUrls: ['./deletesession.component.css']
})

export class DeleteSessionComponent
{
  sessionId: number = 0;
  session: SessionViewData | undefined;
  sessionCode: string = '';
  isDeleting: boolean = false;
  isDeleted: boolean = false;
  isNotDeleted: boolean = false;

  constructor(public http: HttpClient, @Inject('BASE_URL') public baseUrl: string, @Inject(MAT_DIALOG_DATA) public data: DeleteSessionDialogData, public dialogRef: MatDialogRef<DeleteSessionComponent>, private readonly changeDetector: ChangeDetectorRef, private readonly notificationService: NotificationService)
  {
    this.sessionId = data.sessionId;
    this.session = data.sessionData;
  }

  // The delete is allowed only for a session code of 1 to 20 digits while no delete runs
  canDelete(): boolean
  {
    return this.isDeleting === false && /^\d{1,20}$/.test(this.sessionCode.trim());
  }

  deleteSession()
  {
    if (this.http != null && this.sessionId > 0 && this.canDelete())
    {
      this.isDeleting = true;
      this.isNotDeleted = false;

      // The code stays text, a number above 2^53 would change
      const sessionCode = this.sessionCode.trim();

      this.http.delete<boolean>(this.baseUrl + 'api/sessions/deletesession/' + this.sessionId + '/' + sessionCode).subscribe(
      {
        next: (result) =>
        {
          this.isDeleted = result;
          this.isNotDeleted = result === false;
          this.isDeleting = false;

          this.changeDetector.markForCheck();
        },
        error: (err) =>
        {
          console.error(err);

          this.isDeleting = false;
          this.notificationService.showError('Failed to delete session.');
          this.changeDetector.markForCheck();
        },
        complete: () =>
        {
          if (this.isDeleted)
          {
            this.dialogRef.close(true);
          }
        }
      });
    }
  }
}
