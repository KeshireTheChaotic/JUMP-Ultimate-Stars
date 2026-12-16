
/* JUS-CLASS ALCollision_02094f78_Derived_0209cc28::~ALCollision_02094f78_Derived_0209cc28
   [class-derived] slot 0/1 of vtable 0209cc28; resets vtables (destructor) */

undefined4 *
ALCollision_02094f78_Derived_0209cc28::~ALCollision_02094f78_Derived_0209cc28(undefined4 *param_1)

{
  int iVar1;
  
  *param_1 = &vftable;
  if (param_1[0x13] != 0) {
    FUN_0200f18c(param_1[0x13],0x10,8,FUN_0201f6f0);
  }
  ALCollision_02094f78_Derived_0209cef8::ALCollision_02094f78_Derived_0209cef8(param_1);
  iVar1 = FUN_0201a9ec(param_1);
  if (iVar1 == 0) {
    FUN_0201a958(param_1,1);
  }
  return param_1;
}

