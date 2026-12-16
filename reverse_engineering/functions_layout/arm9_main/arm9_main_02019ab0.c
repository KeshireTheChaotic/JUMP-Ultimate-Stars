
/* JUS-CLASS jus_Class_02094c34::vfunc_09 [class-virtual] slot 9 of vtable 02094c34 (own slot, not
   inherited) */

void jus_Class_02094c34::vfunc_09(int param_1,uint param_2)

{
  *(uint *)(param_1 + 8) = *(uint *)(param_1 + 8) & 0xffff7fff | (param_2 & 1) << 0xf;
  return;
}

