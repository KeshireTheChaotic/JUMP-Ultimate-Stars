
void FUN_0217319c(int param_1,int param_2)

{
  byte bVar1;
  
  if (param_2 == 3) {
    return;
  }
  if (3 < param_2) {
    bVar1 = *(char *)(param_1 + 0x104) + 3;
    *(byte *)(param_1 + 0x104) = bVar1;
    if (7 < bVar1) {
      *(undefined1 *)(param_1 + 0x104) = 7;
    }
    return;
  }
  if (3 < param_2) {
    return;
  }
  if (*(byte *)(param_1 + 0x104) < 2) {
    *(undefined1 *)(param_1 + 0x104) = 0;
  }
  else {
    *(byte *)(param_1 + 0x104) = *(byte *)(param_1 + 0x104) - 3;
  }
  return;
}

