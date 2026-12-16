
/* JUS-CLASS jus_Class_02094c34::vfunc_16 [class-virtual] slot 16 of vtable 02094c34 (own slot, not
   inherited) */

void jus_Class_02094c34::vfunc_16(int param_1,ushort param_2,int param_3)

{
  *(ushort *)(param_1 + 0x1c + param_3 * 2) =
       *(ushort *)(param_1 + 0x1c + param_3 * 2) & 0xffe7 | (param_2 & 3) << 3;
  return;
}

