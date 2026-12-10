export class TrackData
{
  index: number = 0;
  name: string | undefined;
  flagName: string | undefined;
  selected: boolean = false;

  constructor(idx: number, name: string)
  {
    this.index = idx;
    this.name = name;
  }
}
