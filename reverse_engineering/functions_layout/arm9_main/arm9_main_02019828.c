
/* JUS-CLASS jus_Class_02094c34::vfunc_04 [class-virtual] slot 4 of vtable 02094c34 (own slot, not
   inherited) */

void jus_Class_02094c34::vfunc_04(int param_1,ushort param_2)

{
  *(ushort *)(param_1 + 0x10) = param_2 & 0x7fff;
  *(undefined2 *)(param_1 + 0x12) = 0xff;
  return;
}

