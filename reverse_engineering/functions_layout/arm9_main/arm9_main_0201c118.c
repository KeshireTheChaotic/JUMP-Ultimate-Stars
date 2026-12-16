
/* JUS-CLASS ALCollision_02094f78_Derived_0209cef8::vfunc_22 [class-virtual] slot 22 of vtable
   0209cef8 (own slot, not inherited) */

void ALCollision_02094f78_Derived_0209cef8::vfunc_22(int *param_1)

{
  if (((*(byte *)((int)param_1 + 0x32) & 0xf) >> 3 != 0) ||
     ((*(byte *)((int)param_1 + 0x32) & 0x1f) >> 4 != 0)) {
    (**(code **)(*param_1 + 0xcc))();
  }
  (**(code **)(*param_1 + 200))();
  return;
}

