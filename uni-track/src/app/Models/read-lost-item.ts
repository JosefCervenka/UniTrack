export interface ReadLostItem {
  id: string;
  name: string;
  description: string;
  lostLocation: string | null;
  givenName: string;
  surname: string;
  ownerId: string;
  statusId: number;
  status: string;
  createdAt: string;
  claimerGivenName?: string | null;
  claimerSurname?: string | null;
  claimerEmail?: string | null;
  claimerPhoneNumber?: string | null;
}
