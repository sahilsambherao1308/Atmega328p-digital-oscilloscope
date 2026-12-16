


MCU = atmega328p
F_CPU = 16000000UL



CC = avr-gcc
OBJCOPY = avr-objcopy
SIZE = avr-size

TARGET = oscilloscope
SRC = src/main.c src/uart.c src/buffer.c src/adc.c src/timer.c src/acquisition.c src/command.c src/packet.c
CFLAGS = -mmcu=$(MCU) \
         -DF_CPU=$(F_CPU) \
         -Os \
         -Wall \
         -Wextra \
         -std=gnu11

all: $(TARGET).hex

$(TARGET).elf: $(SRC)
	$(CC) $(CFLAGS) $(SRC) -o $(TARGET).elf

$(TARGET).hex: $(TARGET).elf
	$(OBJCOPY) -O ihex -R .eeprom $(TARGET).elf $(TARGET).hex
	$(SIZE) --format=avr --mcu=$(MCU) $(TARGET).elf

clean:
	rm -f $(TARGET).elf $(TARGET).hex

.PHONY: all clean
