
/* JUS-CLASS ALCollision_02094f78_Derived_0209cef8::vfunc_47 [class-virtual] slot 47 of vtable
   0209cef8 (own slot, not inherited) */

void ALCollision_02094f78_Derived_0209cef8::vfunc_47(int *param_1,int *param_2)

{
  if (param_1[0xe] == *param_2) {
    return;
  }
  param_1[0xe] = *param_2;
  (**(code **)(*param_1 + 0xcc))();
  return;
}

