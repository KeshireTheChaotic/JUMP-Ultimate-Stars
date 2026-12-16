
/* JUS-CLASS ALTextImp::vfunc_29 [class-virtual] slot 29 of vtable 021d46e8 (own slot, not
   inherited) */

void ALTextImp::vfunc_29(int param_1,undefined4 param_2,undefined4 param_3,undefined4 param_4)

{
  uint uStack_10;
  undefined4 uStack_c;
  
  *(undefined2 *)(param_1 + 0x104) = 0;
  uStack_10 = *(int *)(param_1 + 0xe8) << 0xc;
  uStack_c = param_4;
  FUN_021c6b44(&uStack_10);
  *(short *)(param_1 + 0x106) = *(short *)(param_1 + 0x106) + (short)(uStack_10 >> 0xc);
  if (*(short *)(param_1 + 0xf6) < *(short *)(param_1 + 0x106)) {
    *(short *)(param_1 + 0xf6) = *(short *)(param_1 + 0x106);
  }
  return;
}

