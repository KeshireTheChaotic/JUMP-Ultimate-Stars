
/* JUS-CLASS jus_Class_02094c34::vfunc_13 [class-virtual] slot 13 of vtable 02094c34 (own slot, not
   inherited) */

void jus_Class_02094c34::vfunc_13(int param_1,uint param_2)

{
  *(uint *)(param_1 + 8) = *(uint *)(param_1 + 8) & 0xffffff00 | param_2 & 0xff;
  return;
}

