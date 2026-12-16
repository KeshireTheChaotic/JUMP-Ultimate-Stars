
/* JUS-CLASS ALTextImp::vfunc_32 [class-virtual] slot 32 of vtable 021d46e8 (own slot, not
   inherited) */

void ALTextImp::vfunc_32(int param_1,undefined2 param_2,undefined2 param_3)

{
  *(undefined2 *)(param_1 + 0x104) = param_2;
  *(undefined2 *)(param_1 + 0x106) = param_3;
  if (*(short *)(param_1 + 0xf4) < *(short *)(param_1 + 0x104)) {
    *(short *)(param_1 + 0xf4) = *(short *)(param_1 + 0x104);
  }
  if (*(short *)(param_1 + 0xf6) < *(short *)(param_1 + 0x106)) {
    *(short *)(param_1 + 0xf6) = *(short *)(param_1 + 0x106);
  }
  return;
}

