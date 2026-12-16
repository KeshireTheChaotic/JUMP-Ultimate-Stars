
/* JUS-CLASS ALCollision_02094f78_Derived_02097558::ALCollision_02094f78_Derived_02097558
   [class-derived] stores vtable 02097558 into *this (constructor) */

int * ALCollision_02094f78_Derived_02097558::ALCollision_02094f78_Derived_02097558
                (int *param_1,int param_2,undefined4 *param_3,undefined4 param_4)

{
  undefined4 local_10;
  
  if (param_2 == 0) {
    param_2 = DAT_020a101c;
  }
  local_10 = param_4;
  ALCollision_02094f78_Derived_02095260::ALCollision_02094f78_Derived_02095260(param_1,param_2);
  *param_1 = (int)&vftable;
  *(undefined1 *)(param_1 + 10) = 0;
  *(undefined1 *)((int)param_1 + 0x29) = 0;
  DAT_020a0d48 = DAT_020a0d48 + 1;
  local_10 = *param_3;
  (**(code **)(*param_1 + 0x10))(param_1,&local_10);
  return param_1;
}

