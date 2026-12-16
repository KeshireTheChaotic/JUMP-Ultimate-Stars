
/* JUS-CLASS ALCollision_02094f78_Derived_0209cef8::vfunc_46 [class-virtual] slot 46 of vtable
   0209cef8 (own slot, not inherited) */

void ALCollision_02094f78_Derived_0209cef8::vfunc_46(int *param_1,int *param_2)

{
  if (param_1[0xe] == *param_2) {
    return;
  }
  param_1[0xe] = *param_2;
  param_1[0xf] = *param_2;
  (**(code **)(*param_1 + 0xcc))();
  return;
}

