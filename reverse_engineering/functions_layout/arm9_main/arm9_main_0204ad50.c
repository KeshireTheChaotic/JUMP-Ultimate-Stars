
/* JUS-CLASS ALCollision_02094f78_Derived_0209cef8::vfunc_43 [class-virtual] slot 43 of vtable
   0209cef8 (own slot, not inherited) */

void ALCollision_02094f78_Derived_0209cef8::vfunc_43(int param_1,byte param_2)

{
  *(byte *)(param_1 + 0x32) = *(byte *)(param_1 + 0x32) & 0xfd | (param_2 & 1) << 1;
  return;
}

