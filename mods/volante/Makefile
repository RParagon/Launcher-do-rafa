# Volante do Launcher do Rafa (MinGW-w64)
CC ?= x86_64-w64-mingw32-gcc
ifeq ($(CC),cc)
CC = x86_64-w64-mingw32-gcc
endif
FLAGS = -O2 -s -Wall -Wextra -Werror -static-libgcc
LIBS = -ldinput8 -ldxguid -lwinmm -luser32

rafa_volante.dll: rafa_volante.c
	$(CC) $(FLAGS) -shared -o $@ rafa_volante.c $(LIBS)

teste.exe: teste.c rafa_volante.c
	$(CC) $(FLAGS) -o $@ teste.c $(LIBS) -lxinput1_4

clean:
	rm -f rafa_volante.dll teste.exe
